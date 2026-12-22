using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// 30-second save reminder shown after the user accepts a required restart.
/// Closing the window cancels the restart. The restart itself stays on RebootCoordinator.
/// </summary>
internal sealed class RestartRequiredWaitWindow : Window
{
    internal const int WaitSeconds = 30;

    private readonly TextBlock _message;
    private readonly DispatcherTimer _dots;
    private readonly DispatcherTimer _wait;
    private readonly string _text = AppLanguage.T("Remember to save all open files. Restart in 30 seconds");
    private int _dotCount;
    private bool _completed;

    public RestartRequiredWaitWindow()
    {
        Title = AppLanguage.T("Windows Update Express – Restart");
        NoticeLook.ApplyTo(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ShowActivated = true;

        _message = NoticeLook.Body(_text);
        _message.Margin = new Thickness(0);
        Content = NoticeLook.Card(NoticeLook.Heading(AppLanguage.T("Restart required")), _message);

        _dots = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _dots.Tick += (_, _) =>
        {
            _dotCount = (_dotCount + 1) % 4;
            _message.Text = _text + new string('.', _dotCount);
        };
        _wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(WaitSeconds) };
        _wait.Tick += (_, _) =>
        {
            _completed = true;
            _wait.Stop();
            _dots.Stop();
            try { DialogResult = true; }
            catch { /* dialog may already be closing */ }
            Close();
        };
        Loaded += (_, _) =>
        {
            _dots.Start();
            _wait.Start();
        };
        Closed += (_, _) =>
        {
            _dots.Stop();
            _wait.Stop();
            if (!_completed)
            {
                try { DialogResult = false; }
                catch { /* already closed */ }
            }
        };
    }
}
