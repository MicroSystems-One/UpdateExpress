using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace UpdateExpress.Services.SystemCleaner;

internal sealed class SystemCleanerRow : INotifyPropertyChanged
{
    private bool _selected;
    private bool _norwegian;
    private string _result = "";

    public required SystemCleanerCategory Category { get; init; }
    public required string NameEnglish { get; init; }
    public required string DetailEnglish { get; init; }
    private int _fileCount;
    private long _sizeBytes;

    public int FileCount
    {
        get => _fileCount;
        set
        {
            if (_fileCount == value) return;
            _fileCount = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CountText));
        }
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (_sizeBytes == value) return;
            _sizeBytes = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SizeText));
        }
    }

    public string Name => AppLanguage.ForLanguage(NameEnglish, _norwegian ? "no" : "en");
    public string Detail => AppLanguage.ForLanguage(DetailEnglish, _norwegian ? "no" : "en");
    public string CountText => FileCount.ToString(CultureInfo.CurrentCulture);
    public string SizeText => FormatSize(SizeBytes);

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            OnPropertyChanged();
        }
    }

    public string Result
    {
        get => _result;
        set
        {
            _result = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void RefreshLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(SizeText));
    }

    internal static int CountSelected(IEnumerable<SystemCleanerRow> rows) =>
        rows.Count(row => row.Selected);

    internal static (int Files, long Bytes) SelectedTotals(IEnumerable<SystemCleanerRow> rows)
    {
        int files = 0;
        long bytes = 0;
        foreach (var row in rows)
        {
            if (!row.Selected) continue;
            files += row.FileCount;
            bytes += row.SizeBytes;
        }
        return (files, bytes);
    }

    internal static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes.ToString(CultureInfo.CurrentCulture) + " B";
        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        int unit = -1;
        do
        {
            value /= 1024;
            unit++;
        } while (value >= 1024 && unit < units.Length - 1);
        return value.ToString("0.##", CultureInfo.CurrentCulture) + " " + units[unit];
    }

    internal static string NameEnglishFor(SystemCleanerCategory category) => category switch
    {
        SystemCleanerCategory.System => "System",
        SystemCleanerCategory.Browsers => "Browsers",
        SystemCleanerCategory.Applications => "Applications",
        SystemCleanerCategory.AiTools => "AI Tools",
        SystemCleanerCategory.Gaming => "Gaming",
        SystemCleanerCategory.RecycleBin => "Recycle Bin",
        _ => category.ToString()
    };

    internal static string DetailEnglishFor(SystemCleanerCategory category) => category switch
    {
        SystemCleanerCategory.System => "Temp files, logs, caches, dumps, leftover update files",
        SystemCleanerCategory.Browsers => "Browser caches only. History, passwords, and bookmarks stay.",
        SystemCleanerCategory.Applications => "App caches and developer-tool caches",
        SystemCleanerCategory.AiTools => "Caches and logs from AI apps, if those folders exist",
        SystemCleanerCategory.Gaming => "Launcher and shader caches",
        SystemCleanerCategory.RecycleBin => "Files already in the Recycle Bin",
        _ => ""
    };

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
