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
        (MediaBrush)new BrushConverter().ConvertFromString("#0067C0")!;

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
            idleStatus = _norwegian
                ? $"{_drives.Count} disk(er) funnet."
                : $"{_drives.Count} disk(s) found.";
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
        _readingStatusBase = _norwegian ? "Leser disker" : "Reading disks";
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

        SetDetail(LFirmware, RFirmware, _norwegian ? "Fastvare" : "Firmware", NullDash(d.Firmware));
        SetDetail(LSerial, RSerial, _norwegian ? "Serienummer" : "Serial number", NullDash(d.SerialNumber));
        SetDetail(LInterface, RInterface, _norwegian ? "Grensesnitt" : "Interface", NullDash(d.InterfaceType));
        SetDetail(LBus, RBus, _norwegian ? "Buss" : "Bus", NullDash(d.BusType));
        SetDetail(LMedia, RMedia, _norwegian ? "Medietype" : "Media type", NullDash(d.MediaType));
        SetDetail(LLetters, RLetters, _norwegian ? "Stasjonsbokstav" : "Drive letter", NullDash(d.DriveLetters));

        SmartGrid.ItemsSource = DriveHealthReader.BuildSummaryRows(d, _norwegian);

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.Notes))
        {
            notes.Add(_norwegian
                ? d.Notes
                    .Replace("Storage reliability counters unavailable (often needs administrator).",
                        "Pålitelighetstellere er ikke tilgjengelige (krever ofte administrator).", StringComparison.Ordinal)
                    .Replace("Low-level SMART attribute table not exposed by Windows to this app.",
                        "Detaljert SMART-attributtabell er ikke tilgjengelig via Windows for denne appen.", StringComparison.Ordinal)
                : d.Notes);
        }
        notes.Add(_norwegian
            ? "NVMe/SATA SMART-råverdier som i CrystalDiskInfo krever privilegert disk-IOCTL; Update Express viser Windows sin helsestatus og tellere når de er tilgjengelige."
            : "Full NVMe/SATA SMART raw tables (as in CrystalDiskInfo) need privileged disk IOCTLs; Update Express shows Windows health status and counters when available.");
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

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        Title = norwegian ? "Harddisk helse" : "Harddrive health";
        TitleText.Text = Title;
        SubtitleText.Text = norwegian
            ? "Windows-helseoversikt for lokale disker. Nyttig når en dårlig disk blokkerer oppdateringer."
            : "Windows health summary for local disks. Useful when a failing drive blocks updates.";
        DriveListLabel.Text = norwegian ? "Disker" : "Drives";
        HealthLabelCaption.Text = norwegian ? "Helsestatus" : "Health";
        TempLabelCaption.Text = norwegian ? "Temperatur" : "Temperature";
        SmartHeading.Text = norwegian ? "SMART / helsesammendrag" : "SMART / health summary";
        ColId.Header = "ID";
        ColName.Header = norwegian ? "Attributt" : "Attribute";
        ColRaw.Header = norwegian ? "Verdi" : "Value";
        RefreshButton.Content = norwegian ? "Oppdater" : "Refresh";
        CloseButton.Content = norwegian ? "Lukk" : "Close";
        RebuildList();
        if (DriveList.SelectedItem is DriveListItem item)
            ShowDrive(item.Drive);
    }
}
