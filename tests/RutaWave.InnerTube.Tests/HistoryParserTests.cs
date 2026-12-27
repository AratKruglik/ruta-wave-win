using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class HistoryParserTests
{
    [Fact]
    public void DaysKeepOrderAndTitles()
    {
        var days = HistoryParser.Parse(Fixture.Json("history"));
        Assert.Equal(["Today", "Yesterday"], days.Select(d => d.Title));
        Assert.Equal([2, 1], days.Select(d => d.Entries.Count));
    }

    [Fact]
    public void RowsCarryTheRemovalToken()
    {
        var today = HistoryParser.Parse(Fixture.Json("history"))[0];
        Assert.Equal(["PLACEHOLDER_FEEDBACK_1", "PLACEHOLDER_FEEDBACK_2"], today.Entries.Select(e => e.FeedbackToken));
        Assert.Equal([false, true], today.Entries.Select(e => e.Song.IsVideo));
        Assert.All(today.Entries, e => Assert.False(string.IsNullOrEmpty(e.Song.VideoId.RawValue)));
    }

    [Fact]
    public void RowWithoutATokenIsKept()
    {
        var yesterday = HistoryParser.Parse(Fixture.Json("history"))[1];
        Assert.Equal([null], yesterday.Entries.Select(e => e.FeedbackToken));
    }

    [Fact]
    public void GuestHistoryHasNoDays()
    {
        Assert.Empty(HistoryParser.Parse(Fixture.Json("history-guest")));
    }

    [Fact]
    public void UnknownRootIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => HistoryParser.Parse(JsonNode.Parse("{}")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
