using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using UpdateExpress.Services;
using MediaBrush = System.Windows.Media.Brush;

namespace UpdateExpress;

public partial class DriveHealthWindow : Window
{
    private static readonly MediaBrush StatusIdleBrush =
        (MediaBrush)new BrushConverter().ConvertFromString("#5D5D5D")!;
    private static readonly MediaBrush StatusBusyBrush =
        (MediaBrush)new BrushConverter().ConvertFromString("#005FB8")!;

    private readonly MainWindow _owner;
    private bool _detachOnClose = true;
    private IReadOnlyList<DriveHealthInfo> _drives = Array.Empty<DriveHealthInfo>();
    private readonly ObservableCollection<DriveListItem> _listItems = new();
    private bool _norwegian;
    private DispatcherTimer? _readingStatusTimer;
    private int _readingEllipsisStep;
    private string _readingStatusBase = "Reading disks";

    private sealed class DriveListItem
    {
        public required DriveHealthInfo Drive { get; init; }
        public string Title { get; init; } = "";
        public string Subtitle { get; init; } = "";
    }

    public DriveHealthWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        Owner = owner;
        DriveList.ItemsSource = _listItems;
        Loaded += async (_, _) =>
        {
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
            await ReloadAsync().ConfigureAwait(true);
        };
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        StopReadingStatusAnimation();
        if (_detachOnClose)
            _owner.DetachDriveHealthWindow(this);
    }

    internal void SuppressDetach() => _detachOnClose = false;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ReloadAsync().ConfigureAwait(true);

    private async Task ReloadAsync()
    {
        StartReadingStatusAnimation();
        RefreshButton.IsEnabled = false;
        string? idleStatus = null;
        try
        {
            _drives = await DriveHealthReader.ReadAsync(CancellationToken.None).ConfigureAwait(true);
            RebuildList();
            if (_listItems.Count > 0)
                DriveList.SelectedIndex = 0;
            else
                ClearDetail();
            idleStatus = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                AppLanguage.ForLanguage("{0} disk(s) found.", _norwegian ? "no" : "en"),
                _drives.Count);
        }
        catch (Exception ex)
        {
            idleStatus = ex.Message;
            ClearDetail();
        }
        finally
        {
            SetIdleStatus(idleStatus ?? "");
            RefreshButton.IsEnabled = true;
        }
    }

    private void StartReadingStatusAnimation()
    {
        StopReadingStatusAnimation();
        _readingStatusBase = AppLanguage.ForLanguage("Reading disks", _norwegian ? "no" : "en");
        _readingEllipsisStep = 0;
        StatusText.FontWeight = FontWeights.Bold;
        StatusText.Foreground = StatusBusyBrush;
        ApplyReadingStatusText();
        _readingStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _readingStatusTimer.Tick += ReadingStatusTimer_Tick;
        _readingStatusTimer.Start();
    }

    private void StopReadingStatusAnimation()
    {
        if (_readingStatusTimer is null) return;
        _readingStatusTimer.Stop();
        _readingStatusTimer.Tick -= ReadingStatusTimer_Tick;
        _readingStatusTimer = null;
    }

    private void ReadingStatusTimer_Tick(object? sender, EventArgs e)
    {
        _readingEllipsisStep = (_readingEllipsisStep + 1) % 5;
        ApplyReadingStatusText();
    }

    private void ApplyReadingStatusText()
    {
        // Cycle: "." → ".." → "..." → "...." → "....." then loop.
        int dots = _readingEllipsisStep + 1;
        StatusText.Text = _readingStatusBase + new string('.', dots);
    }

    private void SetIdleStatus(string text)
    {
        StopReadingStatusAnimation();
        StatusText.FontWeight = FontWeights.Normal;
        StatusText.Foreground = StatusIdleBrush;
        StatusText.Text = text;
    }

    private void RebuildList()
    {
        int selected = DriveList.SelectedIndex;
        _listItems.Clear();
        foreach (var d in _drives)
        {
            string letters = string.IsNullOrWhiteSpace(d.DriveLetters) ? "" : d.DriveLetters + " · ";
            string health = DriveHealthReader.HealthLabel(d.Level, _norwegian);
            string temp = d.TemperatureC is double t
                ? t.ToString("0", CultureInfo.InvariantCulture) + " °C"
                : "—";
            _listItems.Add(new DriveListItem
            {
                Drive = d,
                Title = d.DisplayName,
                Subtitle = letters + health + " · " + temp
            });
        }
        if (selected >= 0 && selected < _listItems.Count)
            DriveList.SelectedIndex = selected;
    }

    private void DriveList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (DriveList.SelectedItem is DriveListItem item)
            ShowDrive(item.Drive);
    }

    private void ShowDrive(DriveHealthInfo d)
    {
        ModelText.Text = d.DisplayName;
        CapacityText.Text = d.CapacityText;

        string healthLabel = DriveHealthReader.HealthLabel(d.Level, _norwegian);
        HealthValueText.Text = d.HealthPercent is int p ? $"{healthLabel}  {p} %" : healthLabel;
        var healthBrush = (MediaBrush)new BrushConverter().ConvertFromString(DriveHealthReader.HealthColorHex(d.Level))!;
        HealthBadge.Background = healthBrush;
        TempBadge.Background = healthBrush;

        TempValueText.Text = d.TemperatureC is double t
            ? t.ToString("0", CultureInfo.InvariantCulture) + " °C"
            : "—";

        SetDetail(LFirmware, RFirmware, AppLanguage.ForLanguage("Firmware", _norwegian ? "no" : "en"), NullDash(d.Firmware));
        SetDetail(LSerial, RSerial, AppLanguage.ForLanguage("Serial number", _norwegian ? "no" : "en"), NullDash(d.SerialNumber));
        SetDetail(LInterface, RInterface, AppLanguage.ForLanguage("Interface", _norwegian ? "no" : "en"), NullDash(d.InterfaceType));
        SetDetail(LBus, RBus, AppLanguage.ForLanguage("Bus", _norwegian ? "no" : "en"), NullDash(d.BusType));
        SetDetail(LMedia, RMedia, AppLanguage.ForLanguage("Media type", _norwegian ? "no" : "en"), NullDash(LocalizeDriveValue(d.MediaType)));
        SetDetail(LLetters, RLetters, AppLanguage.ForLanguage("Drive letter", _norwegian ? "no" : "en"), NullDash(d.DriveLetters));

        SmartGrid.ItemsSource = DriveHealthReader.BuildSummaryRows(d, _norwegian);

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.Notes))
        {
            notes.Add(LocalizeDriveNotes(d.Notes));
        }
        notes.Add(AppLanguage.ForLanguage("Full NVMe/SATA SMART raw tables (as in CrystalDiskInfo) need privileged disk IOCTLs; Update Express shows Windows health status and counters when available.", _norwegian ? "no" : "en"));
        NotesText.Text = string.Join(" ", notes);
    }

    private void ClearDetail()
    {
        ModelText.Text = "—";
        CapacityText.Text = "—";
        HealthValueText.Text = "—";
        TempValueText.Text = "—";
        SmartGrid.ItemsSource = null;
        NotesText.Text = "";
        foreach (var tb in new[] { LFirmware, LSerial, LInterface, LBus, LMedia, LLetters, RFirmware, RSerial, RInterface, RBus, RMedia, RLetters })
            tb.Text = "";
    }

    private static void SetDetail(System.Windows.Controls.TextBlock label, System.Windows.Controls.TextBlock value, string caption, string text)
    {
        label.Text = caption + ":";
        value.Text = text;
    }

    private static string NullDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private string LocalizeDriveValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? "";
        return AppLanguage.ForLanguage(value.Trim(), _norwegian ? "no" : "en");
    }

    private string LocalizeDriveNotes(string notes)
    {
        string lang = _norwegian ? "no" : "en";
        return notes
            .Replace("Storage reliability counters unavailable (often needs administrator).",
                AppLanguage.ForLanguage("Storage reliability counters unavailable (often needs administrator).", lang), StringComparison.Ordinal)
            .Replace("Low-level SMART attribute table not exposed by Windows to this app.",
                AppLanguage.ForLanguage("Low-level SMART attribute table not exposed by Windows to this app.", lang), StringComparison.Ordinal);
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        Title = AppLanguage.ForLanguage("Harddrive health", norwegian ? "no" : "en");
        TitleText.Text = Title;
        SubtitleText.Text = AppLanguage.ForLanguage("Windows health summary for local disks. Useful when a failing drive blocks updates.", norwegian ? "no" : "en");
        DriveListLabel.Text = AppLanguage.ForLanguage("Drives", norwegian ? "no" : "en");
        HealthLabelCaption.Text = AppLanguage.ForLanguage("Health", norwegian ? "no" : "en");
        TempLabelCaption.Text = AppLanguage.ForLanguage("Temperature", norwegian ? "no" : "en");
        SmartHeading.Text = AppLanguage.ForLanguage("SMART / health summary", norwegian ? "no" : "en");
        ColId.Header = "ID";
        ColName.Header = AppLanguage.ForLanguage("Attribute", norwegian ? "no" : "en");
        ColRaw.Header = AppLanguage.ForLanguage("Value", norwegian ? "no" : "en");
        RefreshButton.Content = AppLanguage.ForLanguage("Refresh", norwegian ? "no" : "en");
        CloseButton.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        RebuildList();
        if (DriveList.SelectedItem is DriveListItem item)
            ShowDrive(item.Drive);
    }
}

