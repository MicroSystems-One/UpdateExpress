using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace UpdateExpress.Tests;

public class ResultTabChromeTests
{
    [Fact]
    public void LightTheme_KeepsButtonChromeFollowingSelection()
    {
        RunSta(() =>
        {
            EnsureApp();
            var first = Tab("All");
            var second = Tab("Windows Updates");
            var action = new Button { Content = "Export PDF", Height = 27 };
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(first);
            panel.Children.Add(second);
            panel.Children.Add(action);
            var window = Offscreen(panel);
            window.Show();
            window.UpdateLayout();

            ResultTabChrome.SetSelected(first, true);
            ResultTabChrome.SetSelected(second, false);
            window.UpdateLayout();
            AppTheme.Apply(window, dark: false);
            window.UpdateLayout();

            AssertSelected(first, selected: true);
            AssertSelected(second, selected: false);
            Assert.NotEqual(BaseValueSource.Local, Source(Outer(action), Border.BackgroundProperty));

            ResultTabChrome.SetSelected(first, false);
            ResultTabChrome.SetSelected(second, true);
            ClearTabLocals(first);
            ClearTabLocals(second);
            window.UpdateLayout();
            AppTheme.Apply(window, dark: false);
            window.UpdateLayout();

            AssertSelected(first, selected: false);
            AssertSelected(second, selected: true);
            Assert.Equal("#FFFFFFFF", Hex(action.Background));
            Assert.NotEqual("#FF005FB8", Hex(Outer(action).Background));

            window.Close();
        });
    }

    [Fact]
    public void DisabledButton_DoesNotLeaveOuterBackgroundLocal()
    {
        RunSta(() =>
        {
            EnsureApp();
            var button = new Button { Content = "Export PDF", Height = 27, IsEnabled = false };
            var window = Offscreen(button);
            window.Show();
            window.UpdateLayout();

            Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BackgroundProperty));
            Assert.Equal("#FFF3F3F3", Hex(Outer(button).Background));

            button.IsEnabled = true;
            window.UpdateLayout();
            Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BackgroundProperty));
            Assert.Equal("#FFFFFFFF", Hex(Outer(button).Background));

            window.Close();
        });
    }

    private static Button Tab(string content)
    {
        var style = new Style(typeof(Button), Application.Current.TryFindResource(typeof(Button)) as Style);
        style.Triggers.Add(new Trigger
        {
            Property = ResultTabChrome.SelectedProperty,
            Value = true,
            Setters =
            {
                new Setter(Control.BackgroundProperty, Brush("#005FB8")),
                new Setter(Control.ForegroundProperty, Brushes.White),
                new Setter(Control.BorderBrushProperty, Brush("#005FB8"))
            }
        });
        return new Button { Content = content, Height = 27, Style = style };
    }

    private static void ClearTabLocals(Button button)
    {
        button.ClearValue(Control.BackgroundProperty);
        button.ClearValue(Control.ForegroundProperty);
        button.ClearValue(Control.BorderBrushProperty);
        button.ApplyTemplate();
        if (button.Template?.FindName("Outer", button) is Border outer)
        {
            outer.ClearValue(Border.BackgroundProperty);
            outer.ClearValue(Border.BorderBrushProperty);
        }
    }

    private static void AssertSelected(Button button, bool selected)
    {
        Assert.Equal(selected, ResultTabChrome.GetSelected(button));
        string fill = Hex(Outer(button).Background);
        string text = Hex(button.Foreground);
        if (selected)
        {
            Assert.Equal("#FF005FB8", fill);
            Assert.Equal("#FFFFFFFF", text);
        }
        else
        {
            Assert.NotEqual("#FF005FB8", fill);
            Assert.NotEqual("#FFFFFFFF", text);
        }
        Assert.NotEqual(BaseValueSource.Local, Source(Outer(button), Border.BackgroundProperty));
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

    private static void EnsureApp()
    {
        if (Application.Current is null)
        {
            var app = new App();
            app.InitializeComponent();
        }
        else if (Application.Current.Resources.Count == 0 && Application.Current is App app)
        {
            app.InitializeComponent();
        }
    }

    private static void RunSta(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
