using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Large card-like window corners. Windows 11 DWM rounding is smaller than this
/// radius, so the setup window and installer windows use a custom caption instead.
/// </summary>
internal static class RoundedWindowChrome
{
    internal const double CornerRadiusValue = 16;
    internal const double TitleBarHeight = 36;
    internal const string FrameName = "RoundedWindowFrame";

    private static readonly DependencyProperty AppliedProperty = DependencyProperty.RegisterAttached(
        "Applied",
        typeof(bool),
        typeof(RoundedWindowChrome),
        new PropertyMetadata(false));

    private static readonly DependencyProperty FillProperty = DependencyProperty.RegisterAttached(
        "Fill",
        typeof(System.Windows.Media.Brush),
        typeof(RoundedWindowChrome),
        new PropertyMetadata(null));

    private static readonly DependencyProperty RestoreSizeToContentProperty = DependencyProperty.RegisterAttached(
        "RestoreSizeToContent",
        typeof(SizeToContent),
        typeof(RoundedWindowChrome),
        new PropertyMetadata(SizeToContent.Manual));

    internal static bool IsApplied(Window window) =>
        window is not null && (bool)window.GetValue(AppliedProperty);

    /// <summary>
    /// Replace the window body without removing the rounded caption frame.
    /// Hosted install steps and launcher home both swap content this way.
    /// </summary>
    internal static void SetBody(Window window, UIElement? body)
    {
        if (window is null) return;
        if (IsApplied(window)
            && window.Content is Border frame
            && frame.Name == FrameName
            && frame.Child is DockPanel layout)
        {
            UIElement? title = null;
            foreach (UIElement child in layout.Children)
            {
                if (DockPanel.GetDock(child) == Dock.Top)
                {
                    title = child;
                    break;
                }
            }
            layout.Children.Clear();
            if (title is not null)
                layout.Children.Add(title);
            if (body is not null)
                layout.Children.Add(body);
            return;
        }
        window.Content = body;
    }

    internal static bool UsesTransparency(Window window) =>
        IsApplied(window) && (double)window.GetValue(CornerRadiusProperty) > 0;

    private static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.RegisterAttached(
        "CornerRadius",
        typeof(double),
        typeof(RoundedWindowChrome),
        new PropertyMetadata(CornerRadiusValue));

    private static readonly DependencyProperty TitleBarCenterProperty = DependencyProperty.RegisterAttached(
        "TitleBarCenter",
        typeof(UIElement),
        typeof(RoundedWindowChrome),
        new PropertyMetadata(null));

    internal static void Apply(Window window) => Apply(window, CornerRadiusValue, null);

    /// <param name="cornerRadius">0 for square application windows; installer chrome uses <see cref="CornerRadiusValue"/>.</param>
    internal static void Apply(Window window, double cornerRadius, UIElement? titleBarCenter)
    {
        if (window is null || IsApplied(window)) return;
        window.SetValue(AppliedProperty, true);
        window.SetValue(CornerRadiusProperty, cornerRadius);
        if (titleBarCenter is not null)
            window.SetValue(TitleBarCenterProperty, titleBarCenter);

        System.Windows.Media.Brush fill = window.Background as SolidColorBrush ?? ShellChrome.Canvas;
        window.SetValue(FillProperty, fill);
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = cornerRadius > 0;
        window.Background = cornerRadius > 0
            ? System.Windows.Media.Brushes.Transparent
            : fill;
        window.SnapsToDevicePixels = true;

        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = TitleBarHeight,
            ResizeBorderThickness = window.ResizeMode == ResizeMode.NoResize
                ? new Thickness(0)
                : new Thickness(8),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(cornerRadius),
            UseAeroCaptionButtons = false
        });

        ConstrainMaximizedToWorkArea(window);

        if (window.IsLoaded)
            Wrap(window);
        else
            window.Loaded += OnLoaded;
        window.StateChanged += (_, _) =>
        {
            if (window.WindowState == WindowState.Maximized)
                PrepareMaximize(window);
            else if (window.WindowState == WindowState.Normal)
                RestoreSizeToContent(window);
            PaintState(window);
        };
    }

    /// <summary>
    /// WindowStyle.None windows maximize about 7px past the work area, which
    /// covers the taskbar and the window footer. Keep the maximized size inside
    /// the monitor work area so the setup footer and main-window bottom stay visible.
    /// </summary>
    private static void ConstrainMaximizedToWorkArea(Window window)
    {
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            HookMinMaxInfo(window);
        else
            window.SourceInitialized += OnSourceInitialized;
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        window.SourceInitialized -= OnSourceInitialized;
        HookMinMaxInfo(window);
    }

    private static void HookMinMaxInfo(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        HwndSource.FromHwnd(handle)?.AddHook(MinMaxHook);
    }

    private static IntPtr MinMaxHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmGetMinMaxInfo = 0x0024; // WM_GETMINMAXINFO
        if (msg != wmGetMinMaxInfo) return IntPtr.Zero;

        IntPtr monitor = MonitorFromWindow(hwnd, 2);
        if (monitor == IntPtr.Zero) return IntPtr.Zero;

        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;

        var minMax = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        minMax.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
        minMax.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
        minMax.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
        minMax.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
        minMax.ptMaxTrackSize.X = minMax.ptMaxSize.X;
        minMax.ptMaxTrackSize.Y = minMax.ptMaxSize.Y;
        Marshal.StructureToPtr(minMax, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point32 ptReserved;
        public Point32 ptMaxSize;
        public Point32 ptMaxPosition;
        public Point32 ptMinTrackSize;
        public Point32 ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Rect32 rcMonitor;
        public Rect32 rcWork;
        public uint dwFlags;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window) return;
        window.Loaded -= OnLoaded;
        Wrap(window);
    }

    private static void Wrap(Window window)
    {
        if (window.Content is Border existing && existing.Name == FrameName)
        {
            PaintState(window);
            return;
        }

        var body = window.Content as UIElement;
        window.Content = null;
        System.Windows.Media.Brush fill = window.GetValue(FillProperty) as System.Windows.Media.Brush ?? ShellChrome.Canvas;

        var title = BuildTitleBar(window, fill, window.GetValue(TitleBarCenterProperty) as UIElement);
        var layout = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);
        if (body is not null)
            layout.Children.Add(body);

        var frame = new Border
        {
            Name = FrameName,
            Background = fill,
            BorderBrush = ShellChrome.ButtonBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius((double)window.GetValue(CornerRadiusProperty)),
            Child = layout,
            SnapsToDevicePixels = true
        };
        frame.SizeChanged += (_, _) => ClipFrame(frame);
        window.Content = frame;
        PaintState(window);
    }

    private static UIElement BuildTitleBar(Window window, System.Windows.Media.Brush fill, UIElement? center)
    {
        if (center is FrameworkElement centerElement && centerElement.Parent is System.Windows.Controls.Panel centerParent)
            centerParent.Children.Remove(center);

        var bar = new DockPanel
        {
            Height = TitleBarHeight,
            LastChildFill = true,
            Background = fill
        };

        var buttons = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch
        };
        DockPanel.SetDock(buttons, Dock.Right);

        if (window.ResizeMode is ResizeMode.CanMinimize or ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
            buttons.Children.Add(CaptionButton(window, "\uE921", "Minimize", () => window.WindowState = WindowState.Minimized));

        System.Windows.Controls.Button? maximize = null;
        if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            maximize = CaptionButton(window, "\uE922", "Maximize", () => ToggleMaximize(window));
            buttons.Children.Add(maximize);
            window.StateChanged += (_, _) => UpdateMaximizeButton(window, maximize);
        }

        buttons.Children.Add(CaptionButton(window, "\uE8BB", "Close", window.Close, close: true));
        bar.Children.Add(buttons);

        var identity = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 8, 0)
        };
        identity.Children.Add(new System.Windows.Controls.Image
        {
            Source = window.Icon ?? AppIcon.Source,
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        });
        var caption = new TextBlock
        {
            FontFamily = ShellChrome.BodyFont,
            FontSize = 12,
            Foreground = ShellChrome.TextPrimary,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        caption.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Window.Title)) { Source = window });
        identity.Children.Add(caption);
        DockPanel.SetDock(identity, Dock.Left);
        bar.Children.Add(identity);

        if (center is not null)
        {
            WindowChrome.SetIsHitTestVisibleInChrome(center, true);
            var centerHost = new Grid
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
                Margin = new Thickness(180, 0, 150, 0)
            };
            if (center is FrameworkElement centerFrame)
            {
                centerFrame.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
                centerFrame.VerticalAlignment = System.Windows.VerticalAlignment.Center;
                centerFrame.Visibility = Visibility.Visible;
            }
            centerHost.Children.Add(center);
            bar.Children.Add(centerHost);
        }

        if (maximize is not null)
            UpdateMaximizeButton(window, maximize);

        bar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != System.Windows.Input.MouseButton.Left) return;
            if (e.OriginalSource is DependencyObject source && IsInteractiveInTitleBar(source))
                return;
            if (e.ClickCount == 2 &&
                window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
            {
                ToggleMaximize(window);
                e.Handled = true;
                return;
            }
            try
            {
                window.DragMove();
            }
            catch (InvalidOperationException)
            {
                // DragMove throws when the primary button is not down; ignore.
            }
        };

        return bar;
    }

    private static bool IsInteractiveInTitleBar(DependencyObject source)
    {
        for (var node = source; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Button or System.Windows.Controls.Primitives.ButtonBase)
                return true;
        }
        return false;
    }

    private static System.Windows.Controls.Button CaptionButton(Window window, string glyph, string name, Action action, bool close = false)
    {
        var button = new System.Windows.Controls.Button
        {
            Content = new TextBlock
            {
                Text = glyph,
                FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            },
            Width = 46,
            Height = TitleBarHeight,
            Padding = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = ShellChrome.TextPrimary,
            Focusable = false,
            Cursor = System.Windows.Input.Cursors.Arrow,
            ToolTip = AppLanguage.ForLanguage(name, ReminderSchedule.Load().Language)
        };
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        button.MouseEnter += (_, _) =>
        {
            button.Background = close ? ShellChrome.Error : ShellChrome.ButtonBorder;
            button.Foreground = close ? System.Windows.Media.Brushes.White : ShellChrome.TextPrimary;
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = System.Windows.Media.Brushes.Transparent;
            button.Foreground = ShellChrome.TextPrimary;
        };
        return button;
    }

    private static void ToggleMaximize(Window window)
    {
        if (window.WindowState == WindowState.Maximized)
        {
            window.WindowState = WindowState.Normal;
            RestoreSizeToContent(window);
            return;
        }

        PrepareMaximize(window);
        window.WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// SizeToContent.Height keeps a SizeToContent window at its content size even
    /// after WindowState.Maximized. Switch to Manual first so maximize can fill
    /// the work area, then restore SizeToContent when the window is restored.
    /// </summary>
    private static void PrepareMaximize(Window window)
    {
        if (window.SizeToContent == SizeToContent.Manual) return;
        window.SetValue(RestoreSizeToContentProperty, window.SizeToContent);
        if (window.ActualWidth > 0) window.Width = window.ActualWidth;
        if (window.ActualHeight > 0) window.Height = window.ActualHeight;
        window.SizeToContent = SizeToContent.Manual;
    }

    private static void RestoreSizeToContent(Window window)
    {
        if (window.GetValue(RestoreSizeToContentProperty) is SizeToContent saved
            && saved != SizeToContent.Manual)
        {
            window.SizeToContent = saved;
            window.SetValue(RestoreSizeToContentProperty, SizeToContent.Manual);
        }
    }

    private static void UpdateMaximizeButton(Window window, System.Windows.Controls.Button maximize)
    {
        bool restored = window.WindowState == WindowState.Maximized;
        if (maximize.Content is TextBlock glyph)
            glyph.Text = restored ? "\uE923" : "\uE922";
        string name = restored ? "Restore" : "Maximize";
        maximize.ToolTip = AppLanguage.ForLanguage(name, ReminderSchedule.Load().Language);
        System.Windows.Automation.AutomationProperties.SetName(maximize, name);
    }

    private static void PaintState(Window window)
    {
        if (window.Content is not Border frame || frame.Name != FrameName) return;
        bool maximized = window.WindowState == WindowState.Maximized;
        double configured = (double)window.GetValue(CornerRadiusProperty);
        double radius = maximized ? 0 : configured;
        frame.CornerRadius = new CornerRadius(radius);
        frame.BorderThickness = maximized ? new Thickness(0) : new Thickness(1);
        if (WindowChrome.GetWindowChrome(window) is WindowChrome chrome)
            chrome.CornerRadius = new CornerRadius(radius);
        ClipFrame(frame);
    }

    private static void ClipFrame(Border frame)
    {
        double radius = frame.CornerRadius.TopLeft;
        if (radius <= 0 || frame.ActualWidth <= 0 || frame.ActualHeight <= 0)
        {
            frame.Clip = null;
            return;
        }
        frame.Clip = new RectangleGeometry(
            new Rect(0, 0, frame.ActualWidth, frame.ActualHeight),
            radius,
            radius);
    }
}
