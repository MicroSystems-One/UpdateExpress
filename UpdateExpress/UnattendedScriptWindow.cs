using System.IO;
using System.Windows;
using UpdateExpress.Services;
using DockPanel = System.Windows.Controls.DockPanel;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Clipboard = System.Windows.Clipboard;
using Dock = System.Windows.Controls.Dock;
using ScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;

namespace UpdateExpress;

internal sealed class UnattendedScriptWindow : Window
{
    private readonly string _script;
    private readonly TextBox _box;

    internal UnattendedScriptWindow(Window owner, string script, string notes, bool norwegian)
    {
        Owner = owner;
        Title = norwegian ? "Skript for stille installasjon" : "Unattended install script";
        Width = 820;
        Height = 640;
        MinWidth = 640;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShellChrome.ApplyWindow(this);
        AppIcon.Apply(this);

        var root = new DockPanel { Margin = new Thickness(16) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(buttons, Dock.Bottom);

        var copy = new Button { Content = norwegian ? "Kopier" : "Copy", MinWidth = 90, Height = 27, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 0, 10, 0) };
        var save = new Button { Content = norwegian ? "Lagre som .ps1" : "Save as .ps1", MinWidth = 120, Height = 27, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 0, 10, 0) };
        var close = new Button { Content = norwegian ? "Lukk" : "Close", MinWidth = 90, Height = 27, Padding = new Thickness(10, 0, 10, 0), IsCancel = true };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(_script ?? ""); }
            catch (Exception ex)
            {
                UiPrompt.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        save.Click += (_, _) => SaveScript();
        close.Click += (_, _) => Close();
        buttons.Children.Add(copy);
        buttons.Children.Add(save);
        buttons.Children.Add(close);

        var notesBlock = new TextBlock
        {
            Text = notes,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(notesBlock, Dock.Top);

        _script = script;
        _box = new TextBox
        {
            Text = script,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 12,
            AcceptsReturn = true
        };

        root.Children.Add(buttons);
        root.Children.Add(notesBlock);
        root.Children.Add(_box);
        Content = root;
    }

    private void SaveScript()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PowerShell (*.ps1)|*.ps1",
            FileName = "Install-UpdateExpress-Unattended.ps1",
            AddExtension = true,
            DefaultExt = ".ps1"
        };
        if (dialog.ShowDialog(this) != true) return;
        File.WriteAllText(dialog.FileName, _script);
    }
}
