using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Control = System.Windows.Controls.Control;
using DataGrid = System.Windows.Controls.DataGrid;
using Panel = System.Windows.Controls.Panel;
using System.Windows.Shapes;
using Microsoft.Win32;
using UpdateExpress.Services;
using MediaColor = System.Windows.Media.Color;

namespace UpdateExpress;

/// <summary>Applies Settings appearance (light, dark, or Windows) to open windows.</summary>
internal static class AppTheme
{
    private static readonly ConditionalWeakTable<DependencyObject, ThemeState> Themed = new();
    private static bool _started;
    private static bool _dark;

    internal static bool IsDark => _dark;

    internal static void EnsureStarted()
    {
        if (_started) return;
        _started = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnElementLoaded));
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        RefreshMode();
    }

    internal static void ApplyAll()
    {
        EnsureStarted();
        RefreshMode();
        var app = Application.Current;
        if (app is null) return;
        foreach (Window window in app.Windows)
            Apply(window);
    }

    internal static void Apply(Window window)
    {
        EnsureStarted();
        RefreshMode();
        ApplyCore(window, _dark);
    }

    /// <summary>Paint one window with an explicit mode so tests do not share process-wide dark state.</summary>
    internal static void Apply(Window window, bool dark)
    {
        EnsureStarted();
        ApplyCore(window, dark);
    }

    private static void ApplyCore(Window window, bool dark)
    {
        PaintTree(window, dark);
        ApplyInternetAppearance(window);
    }

    private static void ApplyInternetAppearance(DependencyObject root)
    {
        if (root is NetworkInternetView internet)
            internet.ApplyAppearance();
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            ApplyInternetAppearance(VisualTreeHelper.GetChild(root, i));
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window) return;
        // Internet test paints its own gauge chrome after the appearance is known.
        window.Background = RoundedWindowChrome.UsesTransparency(window) ? Brushes.Transparent : ShellChrome.Canvas;
        window.FontFamily = ShellChrome.BodyFont;
        if (window.FontSize < 14)
            window.FontSize = 14;
        Apply(window);
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (!_dark || sender is not DependencyObject node) return;
        PaintNode(node, dark: true);
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color))
            return;
        var app = Application.Current;
        app?.Dispatcher.BeginInvoke(ApplyAll);
    }

    private static void RefreshMode()
    {
        string mode = (ReminderSchedule.Load().Appearance ?? "light").Trim().ToLowerInvariant();
        _dark = mode == "dark" || (mode == "system" && SystemUsesDarkApps());
    }

    private static bool SystemUsesDarkApps()
    {
        try
        {
            object? value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            return value is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void PaintTree(DependencyObject root, bool dark)
    {
        PaintNode(root, dark);
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            PaintTree(VisualTreeHelper.GetChild(root, i), dark);

        if (root is FrameworkElement element)
        {
            if (element.ContextMenu is not null)
                PaintTree(element.ContextMenu, dark);
            if (element is ItemsControl items)
            {
                foreach (var item in items.Items)
                {
                    if (item is DependencyObject child)
                        PaintTree(child, dark);
                }
            }
        }
    }

    private static void PaintNode(DependencyObject node, bool dark)
    {
        var state = Themed.GetValue(node, _ => new ThemeState());
        if (node is Window window)
        {
            PaintBrush(window, Window.BackgroundProperty, MapBackground, state, ThemeSlot.Background, dark);
            PaintBrush(window, Window.ForegroundProperty, MapForeground, state, ThemeSlot.Foreground, dark);
        }
        if (node is Control control)
        {
            PaintBrush(control, Control.BackgroundProperty, MapBackground, state, ThemeSlot.Background, dark);
            PaintBrush(control, Control.ForegroundProperty, MapForeground, state, ThemeSlot.Foreground, dark);
            PaintBrush(control, Control.BorderBrushProperty, MapBorder, state, ThemeSlot.BorderBrush, dark);
        }
        if (node is DataGrid grid)
        {
            PaintBrush(grid, DataGrid.RowBackgroundProperty, MapBackground, state, ThemeSlot.Fill, dark);
            PaintBrush(grid, DataGrid.AlternatingRowBackgroundProperty, MapBackground, state, ThemeSlot.Stroke, dark);
        }
        if (node is Border border)
        {
            PaintBrush(border, Border.BackgroundProperty, MapBackground, state, ThemeSlot.Background, dark);
            PaintBrush(border, Border.BorderBrushProperty, MapBorder, state, ThemeSlot.BorderBrush, dark);
        }
        if (node is Panel panel)
            PaintBrush(panel, Panel.BackgroundProperty, MapBackground, state, ThemeSlot.Background, dark);
        if (node is TextBlock text)
            PaintBrush(text, TextBlock.ForegroundProperty, MapForeground, state, ThemeSlot.Foreground, dark);
        if (node is Shape shape)
        {
            PaintBrush(shape, Shape.FillProperty, MapBackground, state, ThemeSlot.Fill, dark);
            PaintBrush(shape, Shape.StrokeProperty, MapForeground, state, ThemeSlot.Stroke, dark);
        }
        if (node is TextElement textElement)
            PaintBrush(textElement, TextElement.ForegroundProperty, MapForeground, state, ThemeSlot.Foreground, dark);
    }

    /// <summary>
    /// Theme a brush without promoting style, trigger, inherited, or template values to Local.
    /// Local writes freeze TemplateBinding on button chrome (Alle stayed blue after another tab).
    /// Reapply maps from the stored unthemed original so an already-dark brush is not treated
    /// as a reason to reset. Window hits both Window and Control blocks in one PaintNode.
    /// </summary>
    private static void PaintBrush(
        DependencyObject node,
        DependencyProperty property,
        Func<MediaColor, MediaColor?> map,
        ThemeState state,
        ThemeSlot slot,
        bool dark)
    {
        bool marked = state.Active[(int)slot];
        if (!dark)
        {
            if (!marked) return;
            node.InvalidateProperty(property);
            state.Clear(slot);
            return;
        }

        if (!CanTheme(node, property))
        {
            if (marked)
            {
                node.InvalidateProperty(property);
                state.Clear(slot);
            }
            return;
        }

        Brush? current = node.GetValue(property) as Brush;
        if (current is not SolidColorBrush solid)
            return;

        // A second paint sees the mapped brush from SetCurrentValue. Remap from the
        // unthemed original instead of treating #202020 / #2C2C2C as unmapped input.
        Brush? source = current;
        if (marked
            && state.Mapped[(int)slot] is MediaColor mappedNow
            && SameColor(solid.Color, mappedNow)
            && state.Original[(int)slot] is Brush stored)
        {
            source = stored;
        }

        if (source is not SolidColorBrush sourceSolid)
            return;
        MediaColor? mapped = map(sourceSolid.Color);
        if (mapped is null)
        {
            if (marked)
            {
                node.InvalidateProperty(property);
                state.Clear(slot);
            }
            return;
        }

        var brush = new SolidColorBrush(mapped.Value);
        brush.Freeze();
        node.SetCurrentValue(property, brush);
        state.Original[(int)slot] = source;
        state.Mapped[(int)slot] = mapped.Value;
        state.Active[(int)slot] = true;
    }

    private static bool CanTheme(DependencyObject node, DependencyProperty property)
    {
        var source = DependencyPropertyHelper.GetValueSource(node, property).BaseValueSource;
        // Inherited text must keep following the parent. Button template bindings must keep
        // following the templated Button so selected tabs can turn blue.
        if (source is BaseValueSource.Inherited)
            return false;
        if (source is BaseValueSource.ParentTemplate)
            return node is not FrameworkElement element || element.TemplatedParent is not Button;
        // Template-trigger fills (selected nav pill, hamburger hover) do not follow the parent
        // Background, so they still need a dark map.
        return true;
    }

    private static MediaColor? MapBackground(MediaColor color)
    {
        if (Near(color, 0xF7, 0xF7, 0xF7) || Near(color, 0xF3, 0xF6, 0xFB) || Near(color, 0xF3, 0xF3, 0xF3) || Near(color, 0xF9, 0xF9, 0xF9))
            return MediaColor.FromRgb(0x20, 0x20, 0x20);
        if (Near(color, 0xFF, 0xFF, 0xFF))
            return MediaColor.FromRgb(0x2C, 0x2C, 0x2C);
        if (Near(color, 0xF0, 0xF0, 0xF0) || Near(color, 0xF0, 0xF1, 0xF4) || Near(color, 0xF5, 0xF5, 0xF5) || Near(color, 0xED, 0xED, 0xED))
            return MediaColor.FromRgb(0x33, 0x33, 0x33);
        return null;
    }

    private static MediaColor? MapForeground(MediaColor color)
    {
        if (Near(color, 0x24, 0x24, 0x24) || Near(color, 0x00, 0x00, 0x00))
            return MediaColor.FromRgb(0xF3, 0xF3, 0xF3);
        if (Near(color, 0x61, 0x61, 0x61) || Near(color, 0x8A, 0x8A, 0x8A))
            return MediaColor.FromRgb(0xC8, 0xC8, 0xC8);
        if (Near(color, 0x10, 0x7C, 0x41))
            return MediaColor.FromRgb(0x6C, 0xCB, 0x5F);
        if (Near(color, 0xCA, 0x50, 0x10))
            return MediaColor.FromRgb(0xFF, 0xB9, 0x4E);
        if (Near(color, 0xC4, 0x2B, 0x1C))
            return MediaColor.FromRgb(0xFF, 0x99, 0xA4);
        if (Near(color, 0x6A, 0x1B, 0x9A))
            return MediaColor.FromRgb(0xD0, 0xA6, 0xE8);
        if (Near(color, 0x6D, 0x4C, 0x41))
            return MediaColor.FromRgb(0xD7, 0xC2, 0xB8);
        return null;
    }

    private static MediaColor? MapBorder(MediaColor color)
    {
        if (Near(color, 0xF0, 0xF0, 0xF0) || Near(color, 0xE5, 0xE5, 0xE5) || Near(color, 0xE5, 0xE7, 0xEB) || Near(color, 0xED, 0xED, 0xED)
            || Near(color, 0xDF, 0xE5, 0xEC) || Near(color, 0xD0, 0xD0, 0xD0) || Near(color, 0xFF, 0xFF, 0xFF))
            return MediaColor.FromRgb(0x3F, 0x3F, 0x3F);
        return null;
    }

    private static bool Near(MediaColor color, byte r, byte g, byte b) =>
        color.A > 0 && color.R == r && color.G == g && color.B == b;

    private static bool SameColor(MediaColor left, MediaColor right) =>
        left.A == right.A && left.R == right.R && left.G == right.G && left.B == right.B;

    private enum ThemeSlot { Background, Foreground, BorderBrush, Fill, Stroke }

    private sealed class ThemeState
    {
        public readonly Brush?[] Original = new Brush?[5];
        public readonly MediaColor?[] Mapped = new MediaColor?[5];
        public readonly bool[] Active = new bool[5];

        public void Clear(ThemeSlot slot)
        {
            int i = (int)slot;
            Original[i] = null;
            Mapped[i] = null;
            Active[i] = false;
        }
    }
}
