using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class HistoryResetTests
{
    [Fact]
    public void Reset_keeps_successes_and_a_failure_after_the_cutoff()
    {
        var rows = new List<UpdateEntry>
        {
            Row("Vellykket", "2026-12-01 10:00:00"),
            Row("Mislykket", "2026-12-01 11:00:00"),
            Row("Fixed", "2026-12-02 09:00:00"),
            Row("Vellykket med feil", "2026-12-02 10:00:00"),
            Row("Avbrutt", ""),
            Row("Successful", "2026-12-10 08:00:00"),
            Row("Installert", "2026-12-11 08:00:00"),
            Row("Failed", "2026-12-13 21:00:00"),
        };

        HistoryArchive.ApplySuccessOnlyReset(rows, "2026-12-12 19:00:00");

        Assert.Equal(new[] { "Vellykket", "Successful", "Installert", "Failed" }, rows.Select(row => row.Status));
    }

    [Fact]
    public void Empty_cutoff_leaves_every_row()
    {
        var rows = new List<UpdateEntry> { Row("Mislykket", "2026-12-01 11:00:00") };
        HistoryArchive.ApplySuccessOnlyReset(rows, null);
        HistoryArchive.ApplySuccessOnlyReset(rows, "not-a-date");
        Assert.Single(rows);
    }

    [Fact]
    public void Success_without_a_date_stays()
    {
        var rows = new List<UpdateEntry> { Row("Vellykket", "") };
        HistoryArchive.ApplySuccessOnlyReset(rows, "2026-12-12 19:00:00");
        Assert.Single(rows);
    }

    private static UpdateEntry Row(string status, string date) => new()
    {
        Title = "Cumulative update (KB5000001)",
        Status = status,
        Date = date
    };
}
