using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.SharedKernel;

public class IDsTests
{
    public static TheoryData<string> ValidIds =>
    [
        "a",
        "-",
        "_",
        "dQw4w9WgXcQ",
        "PL-_09azAZ",
        new string('a', 64)
    ];

    public static TheoryData<string> InvalidIds =>
    [
        "",
        new string('a', 65),
        "é",
        "\r\n",
        "a b",
        "a/b",
        "a\u0301",
        "a\n"
    ];

    [Theory]
    [MemberData(nameof(ValidIds))]
    public void AcceptsValid(string raw)
    {
        Assert.True(VideoId.TryCreate(raw, out VideoId videoId));
        Assert.Equal(raw, videoId.RawValue);

        Assert.True(PlaylistId.TryCreate(raw, out PlaylistId playlistId));
        Assert.Equal(raw, playlistId.RawValue);

        Assert.True(BrowseId.TryCreate(raw, out BrowseId browseId));
        Assert.Equal(raw, browseId.RawValue);

        Assert.True(ChannelId.TryCreate(raw, out ChannelId channelId));
        Assert.Equal(raw, channelId.RawValue);
    }

    [Theory]
    [MemberData(nameof(InvalidIds))]
    public void RejectsInvalid(string raw)
    {
        Assert.False(VideoId.TryCreate(raw, out _));
        Assert.False(PlaylistId.TryCreate(raw, out _));
        Assert.False(BrowseId.TryCreate(raw, out _));
        Assert.False(ChannelId.TryCreate(raw, out _));
    }
}
