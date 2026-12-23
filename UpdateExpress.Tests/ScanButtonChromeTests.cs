using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ScanButtonChromeTests
{
    [Fact]
    public void Searching_label_is_localized_without_ellipsis()
    {
        Assert.Equal("Søker", UiStrings.Norwegian["Searching"]);
        Assert.Equal("Searching", AppLanguage.ForLanguage("Searching", "en"));
        Assert.Equal("Søker", AppLanguage.ForLanguage("Searching", "no"));
        Assert.Equal("Se etter oppdateringer", AppLanguage.ForLanguage("Check for updates", "no"));
        Assert.DoesNotContain(".", AppLanguage.ForLanguage("Searching", "no"));
        Assert.DoesNotContain(".", AppLanguage.ForLanguage("Searching", "en"));
    }

    [Fact]
    public void Production_scan_button_uses_searching_style_and_keeps_tag_for_localization()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml.cs"));
        string shell = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.Contains("x:Key=\"ScanSearchButton\"", xaml);
        Assert.Contains("Style=\"{StaticResource ScanSearchButton}\"", xaml);
        Assert.Contains("local:ScanButtonChrome.Searching", xaml);
        Assert.Contains("#107C41", xaml);
        Assert.DoesNotContain("BusyEllipsis", code);
        Assert.Contains("Ui(\"Searching\")", code);
        Assert.Contains("ScanButton.Tag = english", code);
        Assert.Contains("ScanButtonChrome.LockWidth", code);
        Assert.Contains("ScanButton.Visibility = _shellPage == \"updates\"", shell);
        Assert.DoesNotContain("SetScanButtonLabel(BusyEllipsis", code);
    }

    [Fact]
    public void Searching_stays_green_with_white_text_when_disabled_and_width_stays_fixed()
    {
        WpfTestHost.Run(() =>
        {
            var label = new TextBlock { Text = "Søker" };
            var button = ScanButton(label);
            var window = Offscreen(button);
            window.Show();
            window.UpdateLayout();

            AssertIdlePrimary(button);

            button.IsEnabled = false;
            ScanButtonChrome.SetSearching(button, true);
            label.Text = "Søker";
            window.UpdateLayout();
            ScanButtonChrome.LockWidth(button);
            window.UpdateLayout();

            AssertSearching(button);
            double locked = button.ActualWidth;
            Assert.True(locked > 0);
            Assert.Equal(locked, button.Width);

            label.Text = "Søker";
            window.UpdateLayout();
            Assert.Equal(locked, button.ActualWidth);
            Assert.Equal(locked, button.Width);

            AppTheme.Apply(window, dark: true);
            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();
            AssertSearching(button);
            Assert.Equal(locked, button.Width);

            ScanButtonChrome.SetSearching(button, false);
            ScanButtonChrome.UnlockWidth(button);
            button.IsEnabled = true;
            label.Text = "Se etter oppdateringer";
            window.UpdateLayout();
            AppTheme.Apply(window, dark: false);
            window.UpdateLayout();

            AssertIdlePrimary(button);
            Assert.True(double.IsNaN(button.Width));

            window.Close();
        });
    }

    [Fact]
    public void Dark_reapply_does_not_freeze_idle_or_searching_brushes()
    {
        WpfTestHost.Run(() =>
        {
            var button = ScanButton(new TextBlock { Text = "Check for updates" });
            var window = Offscreen(button);
            window.Show();
            window.UpdateLayout();

            AppTheme.Apply(window, dark: true);
            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();
            AssertIdlePrimary(button);

            button.IsEnabled = false;
            ScanButtonChrome.SetSearching(button, true);
            window.UpdateLayout();
            AppTheme.Apply(window, dark: true);
            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();
            AssertSearching(button);

            ScanButtonChrome.SetSearching(button, false);
            button.IsEnabled = true;
            window.UpdateLayout();
            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();
            AssertIdlePrimary(button);

            AppTheme.Apply(window, dark: false);
            window.UpdateLayout();
            AssertIdlePrimary(button);

            window.Close();
        });
    }

    private static Button ScanButton(TextBlock label)
    {
        label.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        return new Button
        {
            Content = label,
            Height = 27,
            Padding = new Thickness(12, 0, 12, 0),
            Style = ScanSearchStyle()
        };
    }

    private static Style ScanSearchStyle()
    {
        var style = new Style(typeof(Button), Application.Current.TryFindResource("RowPrimaryButton") as Style
            ?? Application.Current.TryFindResource(typeof(Button)) as Style);
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#005FB8")));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Brush("#0055A8")));
        style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));

        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Outer");
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Control.Background))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        border.SetBinding(Border.BorderBrushProperty, new Binding(nameof(Control.BorderBrush))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;

        template.Triggers.Add(new Trigger
        {
            Property = UIElement.IsMouseOverProperty,
            Value = true,
            Setters = { new Setter(UIElement.OpacityProperty, 0.88, "Outer") }
        });
        var disabled = new MultiTrigger();
        disabled.Conditions.Add(new Condition(UIElement.IsEnabledProperty, false));
        disabled.Conditions.Add(new Condition(ScanButtonChrome.SearchingProperty, false));
        disabled.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#F3F3F3")));
        disabled.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#8A8A8A")));
        template.Triggers.Add(disabled);
        template.Triggers.Add(new Trigger
        {
            Property = ScanButtonChrome.SearchingProperty,
            Value = true,
            Setters =
            {
                new Setter(Control.BackgroundProperty, Brush("#107C41")),
                new Setter(Control.ForegroundProperty, Brushes.White),
                new Setter(Control.BorderBrushProperty, Brush("#107C41"))
            }
        });
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private static void AssertIdlePrimary(Button button)
    {
        Assert.False(ScanButtonChrome.GetSearching(button));
        Assert.Equal("#FF005FB8", Hex(Outer(button).Background));
        Assert.Equal("#FFFFFFFF", Hex(button.Foreground));
        Assert.NotEqual(BaseValueSource.Local, Source(button, Control.BackgroundProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(button, Control.ForegroundProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BackgroundProperty));
    }

    private static void AssertSearching(Button button)
    {
        Assert.True(ScanButtonChrome.GetSearching(button));
        Assert.Equal("#FF107C41", Hex(Outer(button).Background));
        Assert.Equal("#FFFFFFFF", Hex(button.Foreground));
        Assert.NotEqual(BaseValueSource.Local, Source(button, Control.BackgroundProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(button, Control.ForegroundProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(button, Control.BorderBrushProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BackgroundProperty));
        Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BorderBrushProperty));
    }

    private static Border Outer(Button button)
    {
        button.ApplyTemplate();
        return Assert.IsType<Border>(button.Template.FindName("Outer", button));
    }

    private static BaseValueSource Source(DependencyObject node, DependencyProperty property) =>
        DependencyPropertyHelper.GetValueSource(node, property).BaseValueSource;

    private static string Hex(Brush? brush) =>
        brush is SolidColorBrush solid ? solid.Color.ToString() : "";

    private static SolidColorBrush Brush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private static Window Offscreen(UIElement content) => new()
    {
        Content = content,
        Width = 640,
        Height = 120,
        WindowStartupLocation = WindowStartupLocation.Manual,
        Left = -32000,
        Top = -32000,
        ShowInTaskbar = false,
        ShowActivated = false
    };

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
