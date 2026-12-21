using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace UpdateExpress;

/// <summary>
/// Searching chrome for Oppdateringer ScanButton. Kept off Button.Tag because
/// ApplyLanguage stores the English caption in Tag.
/// </summary>
internal static class ScanButtonChrome
{
    public static readonly DependencyProperty SearchingProperty =
        DependencyProperty.RegisterAttached(
            "Searching",
            typeof(bool),
            typeof(ScanButtonChrome),
            new FrameworkPropertyMetadata(false, OnSearchingChanged));

    private static readonly DoubleAnimation SlowPulse = CreatePulse();

    public static bool GetSearching(DependencyObject element) =>
        (bool)element.GetValue(SearchingProperty);

    public static void SetSearching(DependencyObject element, bool value) =>
        element.SetValue(SearchingProperty, value);

    /// <summary>
    /// Hold the searching width so later layout passes cannot resize the button.
    /// Width is a layout value, not a brush.
    /// </summary>
    public static void LockWidth(FrameworkElement element)
    {
        element.ClearValue(FrameworkElement.WidthProperty);
        element.UpdateLayout();
        double width = element.ActualWidth;
        if (width > 0)
            element.Width = width;
    }

    public static void UnlockWidth(FrameworkElement element) =>
        element.ClearValue(FrameworkElement.WidthProperty);

    public static void StopPulse(UIElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.ClearValue(UIElement.OpacityProperty);
    }

    private static void OnSearchingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;
        if (e.NewValue is true)
            StartPulse(element);
        else
            StopPulse(element);
    }

    private static void StartPulse(UIElement element)
    {
        StopPulse(element);
        // Windows "Show animations" / reduced motion. The rest of the app already
        // gates motion on ClientAreaAnimation.
        if (!SystemParameters.ClientAreaAnimation)
            return;
        element.BeginAnimation(UIElement.OpacityProperty, SlowPulse);
    }

    private static DoubleAnimation CreatePulse()
    {
        var pulse = new DoubleAnimation
        {
            From = 1.0,
            To = 0.58,
            Duration = TimeSpan.FromSeconds(1.6),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        pulse.Freeze();
        return pulse;
    }
}
