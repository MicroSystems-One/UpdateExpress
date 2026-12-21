using System.Windows;

namespace UpdateExpress;

/// <summary>
/// Selected state for Oppdateringer result-filter tabs. Kept off Button.Tag because
/// ApplyLanguage stores the English caption in Tag.
/// </summary>
internal static class ResultTabChrome
{
    public static readonly DependencyProperty SelectedProperty =
        DependencyProperty.RegisterAttached(
            "Selected",
            typeof(bool),
            typeof(ResultTabChrome),
            new FrameworkPropertyMetadata(false));

    public static bool GetSelected(DependencyObject element) =>
        (bool)element.GetValue(SelectedProperty);

    public static void SetSelected(DependencyObject element, bool value) =>
        element.SetValue(SelectedProperty, value);
}
