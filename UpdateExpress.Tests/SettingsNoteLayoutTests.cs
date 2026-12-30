using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UpdateExpress.Services;
using Xunit;
using RadioButton = System.Windows.Controls.RadioButton;
using TextBox = System.Windows.Controls.TextBox;

namespace UpdateExpress.Tests;

public class SettingsNoteLayoutTests
{
    [Fact]
    public void Norwegian_note_label_is_Merknad_and_English_stays_Tags()
    {
        Assert.Equal("Merknad", UiStrings.Norwegian["Tags"]);
        Assert.Equal("Merknad", AppLanguage.ForLanguage("Tags", "no"));
        Assert.Equal("Tags", AppLanguage.ForLanguage("Tags", "en"));
        Assert.Equal(
            "Navn på personen som bruker maskinen, eller stedet der maskinen står. Valgfritt, maks 20 tegn.",
            AppLanguage.ForLanguage("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.", "no"));
        Assert.Equal(20, MachineTag.MaxLength);
        Assert.Equal("Kontor", MachineTag.Normalize("  Kontor  "));
    }

    [Fact]
    public void Settings_source_left_aligns_the_note_and_pairs_the_choice_rows()
    {
        string settings = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "SettingsView.cs"));

        Assert.Contains("Name = \"SettingsMachineTag\"", settings);
        Assert.Contains("HorizontalAlignment = System.Windows.HorizontalAlignment.Left", settings);
        Assert.Contains("MaxLength = MachineTag.MaxLength", settings);
        Assert.Contains("ForLanguage(\"Tags\"", settings);
        Assert.Contains("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.", settings);
        Assert.Contains("Name = \"SettingsMachineTagSave\"", settings);
        Assert.Contains("Children = { _machineTag, _saveTag }", settings);
        Assert.Contains("_machineTag.LostFocus += (_, _) => Apply(save: true);", settings);
        Assert.Contains("_saveTag.Click += (_, _) => Apply(save: true);", settings);
        Assert.Contains("ForLanguage(\"Save\"", settings);
        Assert.Equal("Lagre", UiStrings.Norwegian["Save"]);
        Assert.Equal("Save", AppLanguage.ForLanguage("Save", "en"));

        int page = settings.IndexOf("Content = SettingsFormChrome.PageCard", StringComparison.Ordinal);
        Assert.True(page >= 0);
        string visible = settings[page..];
        int connectivity = visible.IndexOf("_connectivityStatus", StringComparison.Ordinal);
        int languageRow = visible.IndexOf("languageAppearanceRow", StringComparison.Ordinal);
        int tag = visible.IndexOf("Children = { _machineTag, _saveTag }", StringComparison.Ordinal);
        int hint = visible.IndexOf("_tagsHint", StringComparison.Ordinal);
        int clockOnPage = visible.IndexOf("clockDateRow", StringComparison.Ordinal);
        Assert.True(connectivity >= 0 && languageRow > connectivity);
        Assert.True(languageRow >= 0 && tag > languageRow && hint > tag && clockOnPage > hint);

        Assert.Contains("Grid.SetColumn(languageBlock, 0)", settings);
        Assert.Contains("Grid.SetColumn(appearanceBlock, 1)", settings);
        Assert.Contains("appearanceBlock.HorizontalAlignment = System.Windows.HorizontalAlignment.Right", settings);
        Assert.Contains("languageAppearanceRow.Children.Add(languageBlock)", settings);
        Assert.Contains("languageAppearanceRow.Children.Add(appearanceBlock)", settings);

        int clockRow = settings.IndexOf("Name = \"SettingsClockDateRow\"", StringComparison.Ordinal);
        Assert.True(clockRow >= 0 && clockRow < page);
        string clockDate = settings[clockRow..page];
        Assert.Contains("Orientation = System.Windows.Controls.Orientation.Horizontal", clockDate);
        Assert.Contains("_clockCaption", clockDate);
        Assert.Contains("_clock12, _clock24", clockDate);
        Assert.Contains("_dateCaption, _dateFormat, _preview", clockDate);
        Assert.Contains("HorizontalAlignment = System.Windows.HorizontalAlignment.Left", clockDate);
        Assert.DoesNotContain("HorizontalAlignment = System.Windows.HorizontalAlignment.Right", clockDate);
        int clockCaption = clockDate.IndexOf("_clockCaption", StringComparison.Ordinal);
        int dateCaption = clockDate.IndexOf("_dateCaption", StringComparison.Ordinal);
        Assert.True(clockCaption >= 0 && dateCaption > clockCaption);
    }

    [Fact]
    public void Settings_layout_left_aligns_the_note_and_keeps_the_paired_rows()
    {
        WpfTestHost.Run(() =>
        {
            var view = new SettingsView(hostedInShell: true);
            var window = new Window
            {
                Content = view,
                Width = 680,
                Height = 720,
                Left = -32000,
                Top = -32000,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            window.Show();
            window.UpdateLayout();

            var languageRow = FindNamed<Grid>(view, "SettingsLanguageAppearanceRow");
            var clockRow = FindNamed<StackPanel>(view, "SettingsClockDateRow");
            var tag = FindNamed<TextBox>(view, "SettingsMachineTag");
            var save = FindNamed<Button>(view, "SettingsMachineTagSave");
            Assert.NotNull(languageRow);
            Assert.NotNull(clockRow);
            Assert.NotNull(tag);
            Assert.NotNull(save);

            RadioButton languageChoice = FindRadio(view, "English", "Norsk");
            RadioButton appearanceChoice = FindRadio(view, "Light", "Lys");
            RadioButton appearanceLast = FindRadio(view, "System");
            RadioButton clockChoice = FindRadio(view, "12h", "24h", "12t", "24t");
            ComboBox dateFormat = FindDescendant<ComboBox>(view)!;
            TextBlock preview = FindPreview(view);

            Assert.Equal(HorizontalAlignment.Left, tag!.HorizontalAlignment);
            Assert.Equal(20, tag.MaxLength);
            Assert.True(tag.ActualWidth > 100);

            Point languageOrigin = languageChoice.TransformToAncestor(view).Transform(new Point(0, 0));
            Point tagOrigin = tag.TransformToAncestor(view).Transform(new Point(0, 0));
            Point saveOrigin = save!.TransformToAncestor(view).Transform(new Point(0, 0));
            TextBlock hint = FindHint(view);
            Point hintOrigin = hint.TransformToAncestor(view).Transform(new Point(0, 0));
            Point appearanceOrigin = appearanceChoice.TransformToAncestor(view).Transform(new Point(0, 0));
            Point clockOrigin = clockChoice.TransformToAncestor(view).Transform(new Point(0, 0));
            Point dateOrigin = dateFormat.TransformToAncestor(view).Transform(new Point(0, 0));
            Point previewOrigin = preview.TransformToAncestor(view).Transform(new Point(0, 0));
            Point rowOrigin = languageRow!.TransformToAncestor(view).Transform(new Point(0, 0));
            Point appearanceRight = appearanceLast.TransformToAncestor(view).Transform(new Point(appearanceLast.ActualWidth, 0));
            Point rowRight = languageRow.TransformToAncestor(view).Transform(new Point(languageRow.ActualWidth, 0));

            Assert.InRange(tagOrigin.X, languageOrigin.X - 2, languageOrigin.X + 2);
            Assert.True(tagOrigin.Y > languageOrigin.Y);
            Assert.True(saveOrigin.X >= tagOrigin.X + tag.ActualWidth - 1);
            Assert.InRange(saveOrigin.Y, tagOrigin.Y - 4, tagOrigin.Y + tag.ActualHeight);
            Assert.True(save.Content as string is "Save" or "Lagre");
            Assert.True(hintOrigin.Y > tagOrigin.Y);
            Assert.InRange(hintOrigin.X, tagOrigin.X - 2, tagOrigin.X + 2);
            Assert.InRange(appearanceOrigin.Y, languageOrigin.Y - 8, languageOrigin.Y + 8);
            Assert.InRange(appearanceLast.TransformToAncestor(view).Transform(new Point(0, 0)).Y, languageOrigin.Y - 8, languageOrigin.Y + 8);
            Assert.True(appearanceOrigin.X > languageOrigin.X + languageChoice.ActualWidth);
            Assert.True(appearanceRight.X > appearanceOrigin.X + appearanceChoice.ActualWidth);
            Assert.InRange(appearanceRight.X, rowRight.X - 8, rowRight.X + 2);
            Assert.True(languageRow.ActualWidth > 400);
            Assert.True(rowOrigin.Y < tagOrigin.Y);

            Assert.InRange(dateOrigin.Y, clockOrigin.Y - 16, clockOrigin.Y + 48);
            Assert.True(dateOrigin.X > clockOrigin.X + clockChoice.ActualWidth);
            Assert.InRange(dateOrigin.X, clockOrigin.X, clockOrigin.X + 220);
            Assert.InRange(previewOrigin.X, dateOrigin.X - 2, dateOrigin.X + 2);
            Assert.True(previewOrigin.Y > dateOrigin.Y);
            Assert.Equal(Orientation.Horizontal, clockRow!.Orientation);

            window.Close();
        });
    }

    private static T? FindNamed<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        if (root is T match && match.Name == name)
            return match;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            T? found = FindNamed<T>(VisualTreeHelper.GetChild(root, i), name);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match)
            return match;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            T? found = FindDescendant<T>(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }

    private static RadioButton FindRadio(DependencyObject root, params string[] labels)
    {
        RadioButton? found = FindRadioCore(root, labels);
        Assert.NotNull(found);
        return found!;
    }

    private static RadioButton? FindRadioCore(DependencyObject root, string[] labels)
    {
        if (root is RadioButton radio && labels.Contains(radio.Content as string))
            return radio;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            RadioButton? found = FindRadioCore(VisualTreeHelper.GetChild(root, i), labels);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static TextBlock FindHint(DependencyObject root)
    {
        TextBlock? found = FindHintCore(root);
        Assert.NotNull(found);
        return found!;
    }

    private static TextBlock? FindHintCore(DependencyObject root)
    {
        if (root is TextBlock text
            && (text.Text.Contains("max 20 characters", StringComparison.Ordinal)
                || text.Text.Contains("maks 20 tegn", StringComparison.Ordinal)))
            return text;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            TextBlock? found = FindHintCore(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }

    private static TextBlock FindPreview(DependencyObject root)
    {
        TextBlock? found = FindPreviewCore(root);
        Assert.NotNull(found);
        return found!;
    }

    private static TextBlock? FindPreviewCore(DependencyObject root)
    {
        if (root is TextBlock text
            && (text.Text.StartsWith("Example:", StringComparison.Ordinal)
                || text.Text.StartsWith("Eksempel:", StringComparison.Ordinal)))
            return text;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            TextBlock? found = FindPreviewCore(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
