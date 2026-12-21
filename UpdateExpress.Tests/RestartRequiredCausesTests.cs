using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class RestartRequiredCausesTests
{
    private static readonly DateTime Boot = new(2026, 12, 21, 14, 0, 0);

    [Fact]
    public void Collect_keeps_only_installs_already_marked_as_needing_restart()
    {
        var causes = RestartRequiredCauses.Collect(
            driverHolds: [("Realtek Audio Driver", "Restart required after WUA driver install")],
            oemHolds:
            [
                new UpdateEntry { Title = "Lenovo BIOS Update", KB = "OEM" }
            ],
            successful:
            [
                new UnattendedRunItem { Id = "app1", Title = "Contoso App", Detail = "Completed (restart needed)", At = Boot.AddHours(1) },
                new UnattendedRunItem { Id = "app2", Title = "Already Fine App", Detail = "Completed", At = Boot.AddHours(1) }
            ],
            history:
            [
                new UpdateEntry
                {
                    Title = "Security Update for Windows (KB5034123)",
                    KB = "KB5034123",
                    Source = "Windows Update Agent — Restart required",
                    Status = "Vellykket",
                    Date = "2026-12-21 15:10:00"
                },
                new UpdateEntry
                {
                    Title = "Unrelated later install",
                    KB = "KB5000001",
                    Source = "Windows Update",
                    Status = "Vellykket",
                    Date = "2026-12-21 15:12:00"
                },
                new UpdateEntry
                {
                    Title = "Older restart install (KB4999999)",
                    Source = "Windows Update Agent — Restart required",
                    Status = "Vellykket",
                    Date = "2026-12-20 09:00:00"
                }
            ],
            bootAt: Boot);

        Assert.Equal(4, causes.Length);
        Assert.Contains(causes, cause => cause.Title == "Realtek Audio Driver");
        Assert.Contains(causes, cause => cause.Title == "Lenovo BIOS Update");
        Assert.Contains(causes, cause => cause.Title == "Contoso App");
        Assert.Contains(causes, cause => cause.Title.Contains("KB5034123"));
        Assert.DoesNotContain(causes, cause => cause.Title == "Already Fine App");
        Assert.DoesNotContain(causes, cause => cause.Title == "Unrelated later install");
        Assert.DoesNotContain(causes, cause => cause.Title.Contains("KB4999999"));
        Assert.DoesNotContain(causes, cause => cause.Title.Contains("KB5000001"));
    }

    [Fact]
    public void Collect_does_not_invent_a_kb_or_a_cause()
    {
        var causes = RestartRequiredCauses.Collect(
            driverHolds: [],
            oemHolds: [],
            successful:
            [
                new UnattendedRunItem { Id = "wu1", Title = "Security intelligence update", Detail = "Completed", At = Boot.AddHours(1) }
            ],
            history:
            [
                new UpdateEntry
                {
                    Title = "Security intelligence update",
                    Source = "WUA-historikk",
                    Status = "Vellykket",
                    Date = "2026-12-21 15:10:00"
                }
            ],
            bootAt: Boot);

        Assert.Empty(causes);
        Assert.False(RestartRequiredCauses.MentionsRestart("Completed"));
        Assert.True(RestartRequiredCauses.MentionsRestart("Completed (restart needed)"));
        Assert.True(RestartRequiredCauses.MentionsRestart("Windows Update Agent — Restart required"));
    }

    [Fact]
    public void Collect_ignores_unattended_restart_records_from_an_earlier_boot()
    {
        var causes = RestartRequiredCauses.Collect(
            driverHolds: [],
            oemHolds: [],
            successful:
            [
                new UnattendedRunItem
                {
                    Id = "app-old",
                    Title = "Contoso App",
                    Detail = "Completed (restart needed)",
                    At = Boot.AddHours(-3)
                },
                new UnattendedRunItem
                {
                    Id = "app-new",
                    Title = "Fabrikam App",
                    Detail = "Completed (restart needed)",
                    At = Boot.AddMinutes(20)
                }
            ],
            history: [],
            bootAt: Boot);

        Assert.Single(causes);
        Assert.Equal("Fabrikam App", causes[0].Title);
        Assert.DoesNotContain(causes, cause => cause.Title == "Contoso App");
    }
}
