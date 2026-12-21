using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Xunit;

namespace UpdateExpress.Tests;

public class AppThemeDarkReapplyTests
{
    [Fact]
    public void DarkApplyTwice_KeepsMappedBrushesIncludingWindowControl()
    {
        WpfTestHost.Run(() =>
        {
            var button = new Button
            {
                Content = "All",
                Height = 27,
                Background = Brush("#FFFFFF"),
                Foreground = Brush("#1C1C1C")
            };
            var window = Offscreen(button, Brush("#F7F7F7"), Brush("#242424"));
            window.Show();
            window.UpdateLayout();

            AppTheme.Apply(window, dark: true);
            AssertDark(window, button);

            // Window is also a Control, so one PaintNode maps Background twice.
            // A second Apply must stay dark, not flip back to light.
            AppTheme.Apply(window, dark: true);
            AssertDark(window, button);

            window.Close();
        });
    }

    [Fact]
    public void ExplicitDarkAndLightApply_StayOnTheRequestedMode()
    {
        WpfTestHost.Run(() =>
        {
            var darkButton = PaintedButton();
            var darkWindow = Offscreen(darkButton, Brush("#F7F7F7"), Brush("#242424"));
            var lightButton = PaintedButton();
            var lightWindow = Offscreen(lightButton, Brush("#F7F7F7"), Brush("#242424"));
            darkWindow.Show();
            lightWindow.Show();
            darkWindow.UpdateLayout();
            lightWindow.UpdateLayout();

            // Production Apply still reads schedule.json into process-wide _dark.
            // Tests pass the mode so a parallel light Apply cannot unpaint this window.
            for (int i = 0; i < 4; i++)
            {
                AppTheme.Apply(darkWindow, dark: true);
                AppTheme.Apply(lightWindow, dark: false);
                AssertDark(darkWindow, darkButton);
                Assert.Equal("#FFFFFFFF", Hex(lightButton.Background));
            }

            darkWindow.Close();
            lightWindow.Close();
        });
    }

    [Fact]
    public void DarkTheme_MapsNavTriggerPillAndKeepsSelectedTabBlue()
    {
        WpfTestHost.Run(() =>
        {
            var nav = NavPill();
            nav.Tag = "Selected";
            var tab = new Button
            {
                Content = "All",
                Height = 27,
                Background = Brush("#005FB8"),
                Foreground = Brushes.White,
                BorderBrush = Brush("#005FB8")
            };
            var search = new TextBox
            {
                Text = "Search",
                Background = Brush("#FFFFFF"),
                Foreground = Brush("#1C1C1C"),
                Height = 27
            };
            var grid = new DataGrid
            {
                RowBackground = Brush("#FFFFFF"),
                AlternatingRowBackground = Brush("#F9F9F9"),
                Background = Brush("#FFFFFF"),
                Height = 40
            };
            var panel = new StackPanel();
            panel.Children.Add(nav);
            panel.Children.Add(tab);
            panel.Children.Add(search);
            panel.Children.Add(grid);
            var window = Offscreen(panel, Brush("#F7F7F7"), Brush("#242424"));
            window.Show();
            window.UpdateLayout();

            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();

            nav.ApplyTemplate();
            var pill = Assert.IsType<Border>(nav.Template.FindName("Bd", nav));
            Assert.Equal("#FF2C2C2C", Hex(pill.Background));
            Assert.Equal("#FF005FB8", Hex(tab.Background));
            Assert.Equal("#FFFFFFFF", Hex(tab.Foreground));
            Assert.Equal("#FF2C2C2C", Hex(search.Background));
            Assert.Equal("#FF2C2C2C", Hex(grid.RowBackground));
            Assert.Equal("#FF202020", Hex(grid.AlternatingRowBackground));

            window.Close();
        });
    }

    [Fact]
    public void DarkTheme_MapsDisabledInstallChromeAndKeepsEnabledPrimaryBlue()
    {
        WpfTestHost.Run(() =>
        {
            var install = InstallButton();
            install.IsEnabled = false;
            var window = Offscreen(install, Brush("#F7F7F7"), Brush("#242424"));
            window.Show();
            window.UpdateLayout();

            AppTheme.Apply(window, dark: true);
            window.UpdateLayout();
            Assert.Equal("#FF333333", Hex(install.Background));
            Assert.Equal("#FFC8C8C8", Hex(install.Foreground));
            Assert.NotEqual("#FFF0F1F4", Hex(install.Background));

            install.IsEnabled = true;
            install.Background = Brush("#005FB8");
            install.Foreground = Brushes.White;
            install.BorderBrush = Brush("#0055A8");
            window.UpdateLayout();
            AppTheme.Apply(window, dark: true);
            Assert.Equal("#FF005FB8", Hex(install.Background));
            Assert.Equal("#FFFFFFFF", Hex(install.Foreground));

            window.Close();
        });
    }

    private static Button InstallButton()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Outer");
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Control.Background))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
        });
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = border;
        template.Triggers.Add(new Trigger
        {
            Property = UIElement.IsEnabledProperty,
            Value = true,
            Setters =
            {
                new Setter(Control.BackgroundProperty, Brush("#005FB8")),
                new Setter(Control.ForegroundProperty, Brushes.White),
                new Setter(Control.BorderBrushProperty, Brush("#0055A8"))
            }
        });
        template.Triggers.Add(new Trigger
        {
            Property = UIElement.IsEnabledProperty,
            Value = false,
            Setters =
            {
                new Setter(Control.BackgroundProperty, Brush("#F0F1F4")),
                new Setter(Control.ForegroundProperty, Brush("#8B95A3")),
                new Setter(Control.BorderBrushProperty, Brush("#E5E5E5"))
            }
        });
        return new Button
        {
            Content = "Install Selected Updates",
            Height = 27,
            Template = template
        };
    }

    private static Button PaintedButton() => new()
    {
        Content = "All",
        Height = 27,
        Background = Brush("#FFFFFF"),
        Foreground = Brush("#1C1C1C")
    };

    private static Button NavPill()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Bd");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = border;
        template.Triggers.Add(new Trigger
        {
            Property = FrameworkElement.TagProperty,
            Value = "Selected",
            Setters = { new Setter(Border.BackgroundProperty, Brushes.White, "Bd") }
        });
        return new Button
        {
            Content = "Health Check status",
            Height = 40,
            Background = Brushes.Transparent,
            Template = template
        };
    }

    private static void AssertDark(Window window, Button button)
    {
        Assert.Equal("#FF202020", Hex(window.Background));
        Assert.Equal("#FFF3F3F3", Hex(window.Foreground));
        Assert.Equal("#FF2C2C2C", Hex(button.Background));
        Assert.Equal("#FFF3F3F3", Hex(button.Foreground));
    }

    private static string Hex(Brush? brush) =>
        brush is SolidColorBrush solid ? solid.Color.ToString() : "";

    private static SolidColorBrush Brush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private static Window Offscreen(UIElement content, Brush background, Brush foreground) => new()
    {
        Content = content,
        Width = 360,
        Height = 220,
        Background = background,
        Foreground = foreground,
        WindowStartupLocation = WindowStartupLocation.Manual,
        Left = -32000,
        Top = -32000,
        ShowInTaskbar = false,
        ShowActivated = false
    };

}
