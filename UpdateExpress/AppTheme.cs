using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using System.Windows.Shapes;
using Microsoft.Win32;
using UpdateExpress.Services;
using MediaColor = System.Windows.Media.Color;

namespace UpdateExpress;

/// <summary>Applies Settings appearance (light, dark, or Windows) to open windows.</summary>
internal static class AppTheme
{
    private static readonly ConditionalWeakTable<DependencyObject, Paint> Originals = new();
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
        PaintTree(window);
        if (window is NetworkSpeedWindow speed)
            speed.ApplyAppearance();
        if (window is NetworkStabilityWindow stability)
            stability.ApplyAppearance();
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window) return;
        // Speed test paints its own gauge chrome after the appearance is known.
        if (window is not NetworkSpeedWindow)
        {
            window.Background = ShellChrome.Canvas;
            window.FontFamily = ShellChrome.BodyFont;
            if (window.FontSize < 14)
                window.FontSize = 14;
        }
        Apply(window);
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (!_dark || sender is not DependencyObject node) return;
        PaintNode(node);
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

    private static void PaintTree(DependencyObject root)
    {
        PaintNode(root);
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            PaintTree(VisualTreeHelper.GetChild(root, i));

        if (root is FrameworkElement element)
        {
            if (element.ContextMenu is not null)
                PaintTree(element.ContextMenu);
            if (element is ItemsControl items)
            {
                foreach (var item in items.Items)
                {
                    if (item is DependencyObject child)
                        PaintTree(child);
                }
            }
        }
    }

    private static void PaintNode(DependencyObject node)
    {
        var paint = Originals.GetValue(node, Snapshot);
        if (node is Window window)
        {
            window.Background = Choose(paint.Background, window.Background, MapBackground);
            window.Foreground = Choose(paint.Foreground, window.Foreground, MapForeground);
        }
        if (node is Control control)
        {
            control.Background = Choose(paint.Background, control.Background, MapBackground);
            control.Foreground = Choose(paint.Foreground, control.Foreground, MapForeground);
            control.BorderBrush = Choose(paint.BorderBrush, control.BorderBrush, MapBorder);
        }
        if (node is Border border)
        {
            border.Background = Choose(paint.Background, border.Background, MapBackground);
            border.BorderBrush = Choose(paint.BorderBrush, border.BorderBrush, MapBorder);
        }
        if (node is Panel panel)
            panel.Background = Choose(paint.Background, panel.Background, MapBackground);
        if (node is TextBlock text)
            text.Foreground = Choose(paint.Foreground, text.Foreground, MapForeground);
        if (node is Shape shape)
        {
            shape.Fill = Choose(paint.Fill, shape.Fill, MapBackground);
            shape.Stroke = Choose(paint.Stroke, shape.Stroke, MapForeground);
        }
        if (node is TextElement textElement)
            textElement.Foreground = Choose(paint.Foreground, textElement.Foreground, MapForeground);
    }

    private static Paint Snapshot(DependencyObject node)
    {
        var paint = new Paint();
        if (node is Window window)
        {
            paint.Background = window.Background;
            paint.Foreground = window.Foreground;
        }
        if (node is Control control)
        {
            paint.Background = control.Background;
            paint.Foreground = control.Foreground;
            paint.BorderBrush = control.BorderBrush;
        }
        if (node is Border border)
        {
            paint.Background = border.Background;
            paint.BorderBrush = border.BorderBrush;
        }
        if (node is Panel panel)
            paint.Background = panel.Background;
        if (node is TextBlock text)
            paint.Foreground = text.Foreground;
        if (node is Shape shape)
        {
            paint.Fill = shape.Fill;
            paint.Stroke = shape.Stroke;
        }
        if (node is TextElement textElement)
            paint.Foreground = textElement.Foreground;
        return paint;
    }

    private static Brush? Choose(Brush? original, Brush? current, Func<MediaColor, MediaColor?> map)
    {
        Brush? source = original ?? current;
        if (!_dark) return source;
        if (source is not SolidColorBrush solid) return source;
        MediaColor? mapped = map(solid.Color);
        if (mapped is null) return source;
        var brush = new SolidColorBrush(mapped.Value);
        brush.Freeze();
        return brush;
    }

    private static MediaColor? MapBackground(MediaColor color)
    {
        if (Near(color, 0xF7, 0xF7, 0xF7) || Near(color, 0xF3, 0xF6, 0xFB) || Near(color, 0xF3, 0xF3, 0xF3) || Near(color, 0xF9, 0xF9, 0xF9))
            return MediaColor.FromRgb(0x20, 0x20, 0x20);
        if (Near(color, 0xFF, 0xFF, 0xFF))
            return MediaColor.FromRgb(0x2C, 0x2C, 0x2C);
        if (Near(color, 0xF0, 0xF0, 0xF0) || Near(color, 0xF5, 0xF5, 0xF5) || Near(color, 0xED, 0xED, 0xED))
            return MediaColor.FromRgb(0x33, 0x33, 0x33);
        return null;
    }

    private static MediaColor? MapForeground(MediaColor color)
    {
        if (Near(color, 0x24, 0x24, 0x24) || Near(color, 0x1C, 0x1C, 0x1C) || Near(color, 0x00, 0x00, 0x00))
            return MediaColor.FromRgb(0xF3, 0xF3, 0xF3);
        if (Near(color, 0x61, 0x61, 0x61) || Near(color, 0x5D, 0x5D, 0x5D) || Near(color, 0x52, 0x61, 0x7A) || Near(color, 0x80, 0x80, 0x80))
            return MediaColor.FromRgb(0xC8, 0xC8, 0xC8);
        return null;
    }

    private static MediaColor? MapBorder(MediaColor color)
    {
        if (Near(color, 0xF0, 0xF0, 0xF0) || Near(color, 0xE5, 0xE5, 0xE5) || Near(color, 0xED, 0xED, 0xED)
            || Near(color, 0xDF, 0xE5, 0xEC) || Near(color, 0xD0, 0xD0, 0xD0) || Near(color, 0xFF, 0xFF, 0xFF))
            return MediaColor.FromRgb(0x3F, 0x3F, 0x3F);
        return null;
    }

    private static bool Near(MediaColor color, byte r, byte g, byte b) =>
        color.A > 0 && color.R == r && color.G == g && color.B == b;

    private sealed class Paint
    {
        public Brush? Background;
        public Brush? Foreground;
        public Brush? BorderBrush;
        public Brush? Fill;
        public Brush? Stroke;
    }
}
