using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Translates English XAML defaults through the localization table.
/// Text that is already translated, data-bound, or not in the table is left unchanged.
/// </summary>
internal static class UiLocalizer
{
    internal static void Apply(DependencyObject root, string? language = null)
    {
        language ??= ReminderSchedule.Load().Language;
        var seen = new HashSet<object>();
        Translate(root, language, seen);
    }

    private static void Translate(object? element, string language, HashSet<object> seen)
    {
        if (element is null || !seen.Add(element)) return;

        if (element is Window window && !string.IsNullOrEmpty(window.Title))
            window.Title = Lookup(window.Title, language);

        if (element is ContentControl control && control.Content is string content)
            control.Content = Lookup(content, language);

        if (element is TextBlock block
            && !string.IsNullOrEmpty(block.Text)
            && !System.Windows.Data.BindingOperations.IsDataBound(block, TextBlock.TextProperty))
            block.Text = Lookup(block.Text, language);

        if (element is System.Windows.Documents.Run run && !string.IsNullOrEmpty(run.Text))
            run.Text = Lookup(run.Text, language);

        if (element is System.Windows.Controls.TextBox box
            && !string.IsNullOrEmpty(box.Text)
            && !System.Windows.Data.BindingOperations.IsDataBound(box, System.Windows.Controls.TextBox.TextProperty))
            box.Text = Lookup(box.Text, language);

        if (element is FrameworkElement tipHost
            && tipHost.ToolTip is string tip
            && tip.Length > 0
            && !System.Windows.Data.BindingOperations.IsDataBound(tipHost, FrameworkElement.ToolTipProperty))
            tipHost.ToolTip = Lookup(tip, language);

        if (element is HeaderedContentControl headered && headered.Header is string header)
            headered.Header = Lookup(header, language);

        if (element is System.Windows.Controls.DataGrid grid)
        {
            foreach (var column in grid.Columns)
            {
                if (column.Header is string columnHeader)
                    column.Header = Lookup(columnHeader, language);
            }
        }

        if (element is HeaderedContentControl nested && nested.Header is DependencyObject headerObject)
            Translate(headerObject, language, seen);

        if (element is DependencyObject logical)
        {
            var children = new List<object>();
            foreach (object child in LogicalTreeHelper.GetChildren(logical))
                children.Add(child);
            foreach (object child in children)
                Translate(child, language, seen);
        }

        if (element is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var visual = (DependencyObject)element;
            int count = VisualTreeHelper.GetChildrenCount(visual);
            var children = new DependencyObject[count];
            for (int i = 0; i < count; i++)
                children[i] = VisualTreeHelper.GetChild(visual, i);
            foreach (var child in children)
                Translate(child, language, seen);
        }
    }

    private static string Lookup(string text, string language)
    {
        if (UiStrings.Norwegian.ContainsKey(text))
            return AppLanguage.ForLanguage(text, language);
        return text;
    }
}
