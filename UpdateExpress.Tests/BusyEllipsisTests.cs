using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class BusyEllipsisTests
{
    [Fact]
    public void Format_cycles_one_through_five_dots()
    {
        Assert.Equal("Søker.", BusyEllipsis.Format("Søker", 0));
        Assert.Equal("Søker..", BusyEllipsis.Format("Søker", 1));
        Assert.Equal("Søker...", BusyEllipsis.Format("Søker", 2));
        Assert.Equal("Søker....", BusyEllipsis.Format("Søker", 3));
        Assert.Equal("Søker.....", BusyEllipsis.Format("Søker", 4));
        Assert.Equal("Søker.", BusyEllipsis.Format("Søker", 5));
        Assert.Equal("Searching..", BusyEllipsis.Format("Searching", 1));
    }

    [Fact]
    public void Searching_ui_string_is_base_without_dots()
    {
        Assert.Equal("Søker", UiStrings.Norwegian["Searching"]);
        Assert.Equal("Searching", AppLanguage.ForLanguage("Searching", "en"));
        Assert.Equal("Søker", AppLanguage.ForLanguage("Searching", "no"));
        Assert.Equal("Søker....", AppLanguage.ForLanguage("Searching....", "no"));
    }
}
