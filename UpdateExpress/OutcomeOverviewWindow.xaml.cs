using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UpdateExpress.Models;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class OutcomeOverviewWindow : Window
{
    private readonly bool _norwegian;
    private readonly bool _showFixIt;
    private readonly bool _showUnresolvedActions;
    public UpdateEntry? FixRequestedEntry { get; private set; }
    public UpdateEntry? ClearUnresolvedEntry { get; private set; }
    public UpdateEntry? HideFromFutureEntry { get; private set; }

    public OutcomeOverviewWindow(
        string kindKey,
        string heading,
        string subtitle,
        IReadOnlyList<UpdateEntry> entries,
        bool showFixIt,
        bool norwegian,
        bool showUnresolvedActions = false)
    {
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        _norwegian = norwegian;
        _showFixIt = showFixIt;
        _showUnresolvedActions = showUnresolvedActions;
        Title = heading;
        HeadingText.Text = heading;
        SubtitleText.Text = subtitle;
        EntriesGrid.ItemsSource = entries.ToList();
        EntriesGrid.LoadingRow += (_, e) =>
        {
            e.Row.Loaded += (_, _) => LocalizeFixButtons(e.Row, norwegian ? "no" : "en");
        };
        FixColumn.Visibility = showFixIt ? Visibility.Visible : Visibility.Collapsed;
        FixSelectedButton.Visibility = showFixIt ? Visibility.Visible : Visibility.Collapsed;
        ClearUnresolvedButton.Visibility = showUnresolvedActions ? Visibility.Visible : Visibility.Collapsed;
        HideFromFutureButton.Visibility = showUnresolvedActions ? Visibility.Visible : Visibility.Collapsed;
        string language = norwegian ? "no" : "en";
        KbColumn.Header = AppLanguage.ForLanguage("KB", language);
        UpdateColumn.Header = AppLanguage.ForLanguage("Update", language);
        StatusColumn.Header = AppLanguage.ForLanguage("Status", language);
        ErrorColumn.Header = AppLanguage.ForLanguage("Error", language);
        DateColumn.Header = AppLanguage.ForLanguage("Date / Time", language);
        CloseButton.Content = AppLanguage.ForLanguage("Close", language);
        FixSelectedButton.Content = AppLanguage.ForLanguage("Fix it", language);
        ClearUnresolvedButton.Content = AppLanguage.ForLanguage("Clear Unresolved", language);
        HideFromFutureButton.Content = AppLanguage.ForLanguage("Hide from future updates", language);
        if (entries.Count == 0)
        {
            SubtitleText.Text = (subtitle + "\n\n" + AppLanguage.ForLanguage("No entries in this category right now.", language)).Trim();
        }
    }

    private void EntriesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool selected = EntriesGrid.SelectedItem is UpdateEntry;
        FixSelectedButton.IsEnabled = _showFixIt && EntriesGrid.SelectedItem is UpdateEntry entry && entry.HasFixableErrorCode;
        ClearUnresolvedButton.IsEnabled = _showUnresolvedActions && selected;
        HideFromFutureButton.IsEnabled = _showUnresolvedActions && selected;
    }

    private void EntriesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (EntriesGrid.SelectedItem is UpdateEntry entry && entry.HasFixableErrorCode)
            RequestFix(entry);
    }

    private void FixIt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UpdateEntry entry })
            RequestFix(entry);
    }

    private void FixSelected_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesGrid.SelectedItem is UpdateEntry entry && entry.HasFixableErrorCode)
            RequestFix(entry);
    }

    private void ClearUnresolved_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesGrid.SelectedItem is not UpdateEntry entry) return;
        ClearUnresolvedEntry = entry;
        DialogResult = true;
        Close();
    }

    private void HideFromFuture_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesGrid.SelectedItem is not UpdateEntry entry) return;
        HideFromFutureEntry = entry;
        DialogResult = true;
        Close();
    }

    private void RequestFix(UpdateEntry entry)
    {
        FixRequestedEntry = entry;
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static void LocalizeFixButtons(DependencyObject root, string language)
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.Button button && button.Content as string == "Fix it")
                button.Content = AppLanguage.ForLanguage("Fix it", language);
            else
                LocalizeFixButtons(child, language);
        }
    }
}
