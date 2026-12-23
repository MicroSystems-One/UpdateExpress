using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using UpdateExpress.Services;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace UpdateExpress;

/// <summary>
/// Next-day summary of an unattended «update until clear» run:
/// Successful vs Failed (skipped-for-failure this run).
/// Soft-dismisses after <paramref name="autoCloseSeconds"/> (default 5 minutes).
/// </summary>
internal sealed class UnattendedRunResultWindow : Window
{
    public bool AutoClosed { get; private set; }

    private readonly DispatcherTimer? _timer;
    private readonly TextBlock? _countdown;

    public UnattendedRunResultWindow(UnattendedUntilClearState state, bool norwegian, int autoCloseSeconds = 300)
    {
        string language = norwegian ? "no" : "en";
        Title = AppLanguage.ForLanguage("Windows Update Express – Overnight update results", language);
        AppIcon.Apply(this);
        Width = 560;
        MinWidth = 480;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Topmost = true;
        ShellChrome.ApplyWindow(this);

        int ok = state.Successful.Count;
        int failed = state.Failed.Count;
        string when = state.CompletedAt?.ToString("dd.MM.yyyy HH:mm")
                      ?? state.ArmedAt?.ToString("dd.MM.yyyy HH:mm")
                      ?? "—";

        var heading = new TextBlock
        {
            Text = AppLanguage.ForLanguage("Overnight updates finished", language),
            FontFamily = ShellChrome.DisplayFont,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = ShellChrome.TextPrimary,
            Margin = new Thickness(0, 0, 0, 6)
        };

        var subtitle = new TextBlock
        {
            Text = AppLanguage.FormatLanguage("Completed {0}. Successful: {1} · Failed (not retried): {2}.", language, when, ok, failed),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ShellChrome.TextSecondary,
            Margin = new Thickness(0, 0, 0, 14),
            LineHeight = 20
        };

        var okBlock = BuildSection(
            AppLanguage.ForLanguage("Successful", language),
            state.Successful.Select(FormatItem).ToList(),
            AppLanguage.ForLanguage("None.", language),
            Color.FromRgb(0x10, 0x7C, 0x41));

        var failBlock = BuildSection(
            AppLanguage.ForLanguage("Failed / skipped", language),
            state.Failed.Select(FormatItem).ToList(),
            AppLanguage.ForLanguage("None.", language),
            Color.FromRgb(0xC4, 0x2B, 0x1C));

        var close = AppDialog.CreateChromeButton(AppLanguage.ForLanguage("Close", language), primary: true, isDefault: true);
        close.Height = 27;
        close.MinHeight = 27;
        close.MaxHeight = 27;
        close.Padding = new Thickness(12, 0, 12, 0);
        close.Click += (_, _) => Close();

        int remaining = Math.Max(30, autoCloseSeconds);
        _countdown = new TextBlock
        {
            Text = AppLanguage.FormatLanguage("Closes automatically in {0}…", language, FormatMmSs(remaining)),
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };

        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 16, 0, 0) };
        DockPanel.SetDock(close, Dock.Right);
        footer.Children.Add(close);
        footer.Children.Add(_countdown);

        Content = new Border
        {
            Margin = new Thickness(16),
            Background = Brushes.White,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(20),
            Child = new StackPanel
            {
                Children = { heading, subtitle, okBlock, failBlock, footer }
            }
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            remaining--;
            if (remaining <= 0)
            {
                _timer.Stop();
                AutoClosed = true;
                Close();
                return;
            }
            if (_countdown is not null)
            {
                _countdown.Text = AppLanguage.FormatLanguage("Closes automatically in {0}…", language, FormatMmSs(remaining));
            }
        };
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private static string FormatMmSs(int seconds)
    {
        int m = seconds / 60;
        int s = seconds % 60;
        return $"{m}:{s:00}";
    }

    private static string FormatItem(UnattendedRunItem item)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(item.Source))
            sb.Append('[').Append(item.Source).Append("] ");
        sb.Append(string.IsNullOrWhiteSpace(item.Title) ? item.Id : item.Title);
        if (!string.IsNullOrWhiteSpace(item.Detail) &&
            !string.Equals(item.Detail, "Failed", StringComparison.OrdinalIgnoreCase))
            sb.Append(" — ").Append(item.Detail);
        return sb.ToString();
    }

    private static UIElement BuildSection(string title, System.Collections.Generic.List<string> lines, string empty, Color accent)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(accent),
            Margin = new Thickness(0, 0, 0, 4)
        });

        if (lines.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = empty,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x61, 0x61, 0x61))
            });
            return panel;
        }

        var box = new WpfTextBox
        {
            Text = string.Join("\n", lines),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontSize = 14,
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Foreground = new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24))
        };
        panel.Children.Add(box);
        return panel;
    }
}
