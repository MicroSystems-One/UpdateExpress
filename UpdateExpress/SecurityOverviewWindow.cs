using System.Windows;
using UpdateExpress.Services.Security;

namespace UpdateExpress;

/// <summary>
/// Window wrapper around <see cref="SecurityOverviewView"/> so existing tests can still
/// construct, inspect, and close the overview. The left menu hosts the view in the main window.
/// </summary>
public class SecurityOverviewWindow : Window
{
    private readonly SecurityOverviewView _page;

    internal SecurityOverviewWindow(bool norwegian, SecurityAssessmentSnapshot? lastCompleted, Func<DateTime, string>? formatTime = null)
    {
        _page = new SecurityOverviewView(norwegian, lastCompleted, formatTime) { ScanOnOpen = false };
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        var area = SystemParameters.WorkArea;
        Width = Math.Max(960, area.Width - 24);
        Height = Math.Max(640, area.Height - 24);
        MinWidth = 960;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Title = _page.PageTitle;
        Content = _page;
        Loaded += (_, _) =>
        {
            if (ScanOnOpen) _ = _page.StartScanAsync();
        };
        Closed += (_, _) => _page.Shutdown();
    }

    internal SecurityAssessmentSnapshot? LastCompleted => _page.LastCompleted;

    internal event Action<SecurityAssessmentSnapshot>? AssessmentCompleted
    {
        add => _page.AssessmentCompleted += value;
        remove => _page.AssessmentCompleted -= value;
    }

    internal bool ScanOnOpen { get; set; } = true;

    internal Task CurrentScan => _page.CurrentScan;

    internal bool IsScanning => _page.IsScanning;

    internal IReadOnlyList<SecurityCheckRowView> Rows => _page.Rows;

    internal Task StartScanAsync() => _page.StartScanAsync();

    internal void CancelScan() => _page.CancelScan();

    public new object? FindName(string name) => _page.FindName(name);
}
