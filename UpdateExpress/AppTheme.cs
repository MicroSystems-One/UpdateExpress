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
    private static readonly ConditionalWeakTable<DependencyObject, ThemeFlags> Themed = new();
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
        if (window is NetworkInternetWindow internet)
            internet.ApplyAppearance();
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window) return;
        // Internet test paints its own gauge chrome after the appearance is known.
        if (window is not NetworkInternetWindow)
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
        var flags = Themed.GetValue(node, _ => new ThemeFlags());
        if (node is Window window)
        {
            PaintBrush(window, Window.BackgroundProperty, MapBackground, flags, ThemeSlot.Background);
            PaintBrush(window, Window.ForegroundProperty, MapForeground, flags, ThemeSlot.Foreground);
        }
        if (node is Control control)
        {
            PaintBrush(control, Control.BackgroundProperty, MapBackground, flags, ThemeSlot.Background);
            PaintBrush(control, Control.ForegroundProperty, MapForeground, flags, ThemeSlot.Foreground);
            PaintBrush(control, Control.BorderBrushProperty, MapBorder, flags, ThemeSlot.BorderBrush);
        }
        if (node is Border border)
        {
            PaintBrush(border, Border.BackgroundProperty, MapBackground, flags, ThemeSlot.Background);
            PaintBrush(border, Border.BorderBrushProperty, MapBorder, flags, ThemeSlot.BorderBrush);
        }
        if (node is Panel panel)
            PaintBrush(panel, Panel.BackgroundProperty, MapBackground, flags, ThemeSlot.Background);
        if (node is TextBlock text)
            PaintBrush(text, TextBlock.ForegroundProperty, MapForeground, flags, ThemeSlot.Foreground);
        if (node is Shape shape)
        {
            PaintBrush(shape, Shape.FillProperty, MapBackground, flags, ThemeSlot.Fill);
            PaintBrush(shape, Shape.StrokeProperty, MapForeground, flags, ThemeSlot.Stroke);
        }
        if (node is TextElement textElement)
            PaintBrush(textElement, TextElement.ForegroundProperty, MapForeground, flags, ThemeSlot.Foreground);
    }

    /// <summary>
    /// Theme a brush without promoting style, trigger, inherited, or template values to Local.
    /// Local writes freeze TemplateBinding on button chrome (Alle stayed blue after another tab).
    /// </summary>
    private static void PaintBrush(
        DependencyObject node,
        DependencyProperty property,
        Func<MediaColor, MediaColor?> map,
        ThemeFlags flags,
        ThemeSlot slot)
    {
        bool marked = flags.Get(slot);
        if (!_dark)
        {
            if (!marked) return;
            node.InvalidateProperty(property);
            flags.Set(slot, false);
            return;
        }

        if (!CanTheme(node, property))
        {
            if (marked)
            {
                node.InvalidateProperty(property);
                flags.Set(slot, false);
            }
            return;
        }

        Brush? current = node.GetValue(property) as Brush;
        if (current is not SolidColorBrush solid)
            return;
        MediaColor? mapped = map(solid.Color);
        if (mapped is null)
        {
            if (marked)
            {
                node.InvalidateProperty(property);
                flags.Set(slot, false);
            }
            return;
        }

        var brush = new SolidColorBrush(mapped.Value);
        brush.Freeze();
        node.SetCurrentValue(property, brush);
        flags.Set(slot, true);
    }

    private static bool CanTheme(DependencyObject node, DependencyProperty property)
    {
        var source = DependencyPropertyHelper.GetValueSource(node, property).BaseValueSource;
        // Inherited text and templated Outer fills must keep following the parent Button.
        return source is not BaseValueSource.Inherited
            and not BaseValueSource.ParentTemplate
            and not BaseValueSource.ParentTemplateTrigger;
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

    private enum ThemeSlot { Background, Foreground, BorderBrush, Fill, Stroke }

    private sealed class ThemeFlags
    {
        private int _bits;
        public bool Get(ThemeSlot slot) => (_bits & (1 << (int)slot)) != 0;
        public void Set(ThemeSlot slot, bool value)
        {
            int mask = 1 << (int)slot;
            if (value) _bits |= mask;
            else _bits &= ~mask;
        }
    }
}
