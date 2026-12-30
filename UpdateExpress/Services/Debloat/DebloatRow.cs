using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UpdateExpress.Services.Debloat;

/// <summary>One Debloat list row. Selection lives on the model so the Remove count can follow it.</summary>
internal sealed class DebloatRow : INotifyPropertyChanged
{
    private bool _selected;
    private string _result = "";
    private string _reasonEnglish = "";
    private bool _norwegian;

    public required string Name { get; init; }
    public required string PackageFullName { get; init; }
    public required string Publisher { get; init; }
    public string DisplayName => Name;
    public string Reason => AppLanguage.ForLanguage(_reasonEnglish, _norwegian ? "no" : "en");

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

    public static DebloatRow FromOffer(DebloatOffer offer, bool norwegian)
    {
        return new DebloatRow
        {
            Name = offer.App.Name,
            PackageFullName = offer.App.PackageFullName,
            Publisher = ShortPublisher(offer.App.Publisher),
            _reasonEnglish = offer.ReasonEnglish,
            _norwegian = norwegian
        };
    }

    public void RefreshLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        OnPropertyChanged(nameof(Reason));
    }

    internal static int CountSelected(IEnumerable<DebloatRow> rows) =>
        rows.Count(row => row.Selected);

    private static string ShortPublisher(string publisher)
    {
        if (string.IsNullOrWhiteSpace(publisher)) return "";
        const string prefix = "CN=";
        if (publisher.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            int comma = publisher.IndexOf(',');
            return comma > prefix.Length ? publisher[prefix.Length..comma] : publisher[prefix.Length..];
        }
        return publisher;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
