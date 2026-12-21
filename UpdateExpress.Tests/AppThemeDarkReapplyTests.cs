using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace UpdateExpress.Tests;

public class AppThemeDarkReapplyTests
{
    [Fact]
    public void DarkApplyTwice_KeepsMappedBrushesIncludingWindowControl()
    {
        RunSta(() =>
        {
            EnsureApp();
            bool? previous = AppTheme.ForceDarkForTests;
            AppTheme.ForceDarkForTests = true;
            try
            {
                var button = new Button
                {
                    Content = "All",
                    Height = 27,
                    Background = Brush("#FFFFFF"),
                    Foreground = Brush("#1C1C1C")
                };
                var window = new Window
                {
                    Content = button,
                    Width = 320,
                    Height = 120,
                    Background = Brush("#F7F7F7"),
                    Foreground = Brush("#242424"),
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000,
                    ShowInTaskbar = false,
                    ShowActivated = false
                };
                window.Show();
                window.UpdateLayout();

                AppTheme.Apply(window);
                AssertDark(window, button);

                // Window is also a Control, so one PaintNode maps Background twice.
                // A second ApplyAll-style pass must stay dark, not flip back to light.
                AppTheme.Apply(window);
                AssertDark(window, button);

                window.Close();
            }
            finally
            {
                AppTheme.ForceDarkForTests = previous;
            }
        });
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
