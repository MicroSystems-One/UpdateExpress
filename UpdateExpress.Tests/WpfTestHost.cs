using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace UpdateExpress.Tests;

/// <summary>
/// One STA dispatcher and one Application for the testhost. Closing a test window
/// must not shut WPF down, and later tests must not start a second STA against a
/// dead Application.Current.
/// </summary>
internal static class WpfTestHost
{
    private static readonly object Gate = new();
    private static Dispatcher? dispatcher;

    public static void Run(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        EnsureDispatcher().Invoke(() =>
        {
            try
            {
                EnsureApp();
                body();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        failure?.Throw();
    }

    private static Dispatcher EnsureDispatcher()
    {
        lock (Gate)
        {
            if (dispatcher is { HasShutdownStarted: false })
                return dispatcher;

            var ready = new ManualResetEventSlim(false);
            Dispatcher? created = null;
            var thread = new Thread(() =>
            {
                created = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            })
            {
                IsBackground = true,
                Name = "WpfTestHost"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
            dispatcher = created;
            return dispatcher!;
        }
    }

    private static void EnsureApp()
    {
        EnsureResourceAssembly();
        if (Application.Current is null)
        {
            var app = new App();
            app.InitializeComponent();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            return;
        }

        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (Application.Current.Resources.Count == 0 && Application.Current is App existing)
            existing.InitializeComponent();
    }

    private static void EnsureResourceAssembly()
    {
        try
        {
            var appAssembly = typeof(App).Assembly;
            if (!ReferenceEquals(Application.ResourceAssembly, appAssembly))
                Application.ResourceAssembly = appAssembly;
        }
        catch
        {
            // ResourceAssembly is locked after the first pack URI load.
        }
    }
}
