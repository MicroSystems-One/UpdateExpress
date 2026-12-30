using System.IO;
using UpdateExpress.Services.Debloat;
using Xunit;

namespace UpdateExpress.Tests;

public class DebloatPolicyTests
{
    [Theory]
    [InlineData("Microsoft.WindowsStore")]
    [InlineData("Microsoft.DesktopAppInstaller")]
    [InlineData("Microsoft.StorePurchaseApp")]
    [InlineData("Microsoft.SecHealthUI")]
    [InlineData("Microsoft.AAD.BrokerPlugin")]
    [InlineData("Microsoft.LockApp")]
    [InlineData("Microsoft.Windows.ShellExperienceHost")]
    [InlineData("Microsoft.Windows.StartMenuExperienceHost")]
    [InlineData("windows.immersivecontrolpanel")]
    [InlineData("Microsoft.XboxIdentityProvider")]
    [InlineData("Microsoft.GamingServices")]
    [InlineData("Microsoft.VCLibs.140.00")]
    [InlineData("Microsoft.UI.Xaml.2.8")]
    [InlineData("Microsoft.WindowsAppRuntime.1.5")]
    [InlineData("UpdateExpress")]
    [InlineData("Microsoft.MicrosoftEdge")]
    public void Protected_packages_are_never_offered(string name)
    {
        var app = App(name);
        Assert.True(DebloatPolicy.IsProtected(app));
        Assert.False(DebloatPolicy.IsOffered(app));
    }

    [Theory]
    [InlineData("Microsoft.BingNews")]
    [InlineData("Microsoft.BingWeather")]
    [InlineData("Microsoft.MicrosoftSolitaireCollection")]
    [InlineData("Clipchamp.Clipchamp")]
    [InlineData("SpotifyAB.SpotifyMusic")]
    [InlineData("king.com.CandyCrushSaga")]
    [InlineData("Microsoft.XboxGamingOverlay")]
    public void Allow_listed_consumer_apps_are_offered(string name)
    {
        var app = App(name);
        Assert.False(DebloatPolicy.IsProtected(app));
        Assert.True(DebloatPolicy.IsOffered(app));
        Assert.False(string.IsNullOrWhiteSpace(DebloatPolicy.ReasonEnglish(app)));
    }

    [Fact]
    public void Framework_nonremovable_and_unknown_packages_stay()
    {
        Assert.False(DebloatPolicy.IsOffered(App("Microsoft.BingNews", framework: true)));
        Assert.False(DebloatPolicy.IsOffered(App("Microsoft.BingNews", nonRemovable: true)));
        Assert.False(DebloatPolicy.IsOffered(App("Contoso.LineOfBusiness")));
        Assert.True(DebloatPolicy.IsProtected(App("Microsoft.BingNews", framework: true)));
    }

    [Fact]
    public void Offer_list_keeps_name_publisher_and_reason()
    {
        var offers = DebloatPolicy.OfferFrom(
        [
            App("Microsoft.BingNews", publisher: "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"),
            App("Microsoft.WindowsStore"),
            App("Microsoft.SecHealthUI")
        ]);

        Assert.Single(offers);
        Assert.Equal("Microsoft.BingNews", offers[0].App.Name);
        Assert.Contains("Microsoft Corporation", offers[0].App.Publisher);
        Assert.Contains("news", offers[0].ReasonEnglish, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task No_selection_means_no_removal()
    {
        var offers = DebloatPolicy.OfferFrom([App("Microsoft.BingNews"), App("Microsoft.BingWeather")]);
        var remover = new RecordingRemover();

        var empty = DebloatRemoval.PackagesToRemove(offers, Array.Empty<string>());
        Assert.Empty(empty);

        var none = await DebloatRemoval.ExecuteAsync(offers, Array.Empty<string>(), remover, CancellationToken.None);
        Assert.Empty(none);
        Assert.Equal(0, remover.Calls);

        var missing = await DebloatRemoval.ExecuteAsync(offers, null, remover, CancellationToken.None);
        Assert.Empty(missing);
        Assert.Equal(0, remover.Calls);
    }

    [Fact]
    public async Task Selected_protected_package_is_still_not_removed()
    {
        var store = App("Microsoft.WindowsStore");
        var news = App("Microsoft.BingNews");
        var offers = new[]
        {
            new DebloatOffer { App = store, ReasonEnglish = "should not be offered" },
            new DebloatOffer { App = news, ReasonEnglish = DebloatPolicy.ReasonEnglish(news) }
        };
        var remover = new RecordingRemover();

        var results = await DebloatRemoval.ExecuteAsync(
            offers,
            [store.PackageFullName, news.PackageFullName],
            remover,
            CancellationToken.None);

        Assert.Single(results);
        Assert.Equal(news.PackageFullName, results[0].PackageFullName);
        Assert.Equal(1, remover.Calls);
        Assert.DoesNotContain(store.PackageFullName, remover.Removed);
    }

    [Fact]
    public void Selection_count_follows_the_row_model_not_the_previous_click()
    {
        var news = DebloatRow.FromOffer(
            new DebloatOffer { App = App("Microsoft.BingNews"), ReasonEnglish = "news" },
            norwegian: false);
        var weather = DebloatRow.FromOffer(
            new DebloatOffer { App = App("Microsoft.BingWeather"), ReasonEnglish = "weather" },
            norwegian: false);
        var rows = new[] { news, weather };
        int seen = DebloatRow.CountSelected(rows);
        news.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DebloatRow.Selected))
                seen = DebloatRow.CountSelected(rows);
        };
        weather.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DebloatRow.Selected))
                seen = DebloatRow.CountSelected(rows);
        };

        Assert.Equal(0, seen);
        news.Selected = true;
        Assert.Equal(1, seen);
        Assert.Equal(1, DebloatRow.CountSelected(rows));
        weather.Selected = true;
        Assert.Equal(2, seen);
        news.Selected = false;
        Assert.Equal(1, seen);
        weather.Selected = false;
        Assert.Equal(0, seen);
    }

    [Fact]
    public void Debloat_view_refreshes_remove_from_row_selection_changes()
    {
        string root = RepoRoot();
        string view = File.ReadAllText(Path.Combine(root, "UpdateExpress", "DebloatView.xaml.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "DebloatView.xaml"));

        Assert.Contains("row.PropertyChanged += Row_PropertyChanged;", view);
        Assert.Contains("e.PropertyName is null or nameof(DebloatRow.Selected)", view);
        Assert.Contains("DebloatRow.CountSelected(_rows)", view);
        Assert.DoesNotContain("Selection_Changed", view);
        Assert.DoesNotContain("Selection_Changed", xaml);
        Assert.Contains("IsChecked=\"{Binding Selected, Mode=TwoWay}\"", xaml);
        Assert.Contains("SelectAll_Click", view);
        Assert.Contains("DeselectAll_Click", view);
        Assert.Contains("Remove the selected apps from this user account?", view);
    }

    [Fact]
    public void Scanner_parses_one_or_many_appx_rows()
    {
        var many = DebloatScanner.ParsePackages(
            "[{\"Name\":\"Microsoft.BingNews\",\"Publisher\":\"Microsoft\",\"PackageFullName\":\"Microsoft.BingNews_1.0.0.0_neutral__8wekyb3d8bbwe\",\"PackageFamilyName\":\"Microsoft.BingNews_8wekyb3d8bbwe\",\"IsFramework\":false,\"NonRemovable\":false,\"SignatureKind\":3}]");
        Assert.Single(many);
        Assert.Equal("Microsoft.BingNews", many[0].Name);
        Assert.Equal("Store", many[0].SignatureKind);

        var one = DebloatScanner.ParsePackages(
            "{\"Name\":\"Microsoft.WindowsStore\",\"Publisher\":\"Microsoft\",\"PackageFullName\":\"Microsoft.WindowsStore_1.0.0.0_neutral__8wekyb3d8bbwe\",\"PackageFamilyName\":\"Microsoft.WindowsStore_8wekyb3d8bbwe\",\"IsFramework\":false,\"NonRemovable\":true,\"SignatureKind\":\"System\"}");
        Assert.Single(one);
        Assert.True(one[0].NonRemovable);
        Assert.False(DebloatPolicy.IsOffered(one[0]));
    }

    private static DebloatInstalledApp App(
        string name,
        string publisher = "CN=Microsoft Corporation",
        bool framework = false,
        bool nonRemovable = false) =>
        new()
        {
            Name = name,
            Publisher = publisher,
            PackageFullName = name + "_1.0.0.0_neutral__8wekyb3d8bbwe",
            PackageFamilyName = name + "_8wekyb3d8bbwe",
            IsFramework = framework,
            NonRemovable = nonRemovable,
            SignatureKind = "Store"
        };

    private sealed class RecordingRemover : IDebloatRemover
    {
        public int Calls { get; private set; }
        public List<string> Removed { get; } = new();

        public Task<DebloatRemovalResult> RemoveAsync(DebloatInstalledApp app, CancellationToken cancellationToken)
        {
            Calls++;
            Removed.Add(app.PackageFullName);
            return Task.FromResult(new DebloatRemovalResult
            {
                PackageFullName = app.PackageFullName,
                Name = app.Name,
                Succeeded = true,
                Detail = "Removed."
            });
        }
    }

    private static string RepoRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
