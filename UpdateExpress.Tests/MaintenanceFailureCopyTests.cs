using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class MaintenanceFailureCopyTests
{
    private static string EnFormat(string key, object[] args) => string.Format(key, args);

    [Fact]
    public void Recorded_kb_comes_from_the_title_then_the_detail()
    {
        Assert.Equal("KB2267602", MaintenanceFailureCopy.RecordedKb(
            "KB2267602 — Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus – KB2267602 (versjon 1.467.28.0) – Gjeldende kanal (bred)",
            "ID=cdbb87cd-61d4-47b5-bfe8-cfd21cf0105: not returned by current WUA search"));
        Assert.Equal("KB5034123", MaintenanceFailureCopy.RecordedKb(
            "Security Update for Windows",
            "KB5034123: not returned by current WUA search"));
        Assert.Equal("KB5001", MaintenanceFailureCopy.RecordedKb("kb5001", null));
        Assert.Null(MaintenanceFailureCopy.RecordedKb("Contoso App", "Failed"));
        Assert.Null(MaintenanceFailureCopy.RecordedKb(
            "Security intelligence update for Microsoft Defender Antivirus",
            "ID=cdbb87cd-61d4-47b5-bfe8-cfd21cf0105: not returned by current WUA search"));
    }

    [Fact]
    public void Display_name_adds_a_recorded_kb_once_and_leaves_names_without_one()
    {
        Assert.Equal(
            "Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus (KB2267602)",
            MaintenanceFailureCopy.DisplayName(
                "KB2267602 — Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus – KB2267602 (versjon 1.467.28.0) – Gjeldende kanal (bred)",
                "not returned by current WUA search",
                EnFormat));
        Assert.Equal("KB5001", MaintenanceFailureCopy.DisplayName("KB5001", "Install failed", EnFormat));
        Assert.Equal("Contoso App", MaintenanceFailureCopy.DisplayName("Contoso App", "Failed", EnFormat));
        Assert.Equal(
            "2026-12 Cumulative Update for Windows 11 (KB5072033)",
            MaintenanceFailureCopy.DisplayName(
                "2026-12 Cumulative Update for Windows 11 (KB5072033)",
                "already installed",
                EnFormat));
        Assert.Equal(
            "Security intelligence update for Microsoft Defender Antivirus",
            MaintenanceFailureCopy.DisplayName(
                "Security intelligence update for Microsoft Defender Antivirus",
                "Failed",
                EnFormat));
    }
}
