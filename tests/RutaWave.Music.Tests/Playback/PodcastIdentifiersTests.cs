using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.Music.Tests.Playback;

public sealed class PodcastIdentifiersTests
{
    [Fact]
    public void ShowBrowseIdMapsToItsBarePlaylistId() =>
        Assert.Equal("PLabc", new Podcast("MPSPPLabc", "Show").PlaylistId?.RawValue);

    [Fact]
    public void NonShowBrowseIdHasNoPlaylistId() =>
        Assert.Null(new Podcast("MPREb_x", "Album").PlaylistId);

    [Fact]
    public void EpisodeBrowseIdMapsToItsVideoId() =>
        Assert.Equal("dQw4w9WgXcQ", Episode.VideoIdFromBrowseId("MPEDdQw4w9WgXcQ")?.RawValue);

    [Fact]
    public void OtherBrowseIdsAreNotEpisodes()
    {
        Assert.Null(Episode.VideoIdFromBrowseId("MPSPPLabc"));
        Assert.Null(Episode.VideoIdFromBrowseId("dQw4w9WgXcQ"));
    }
}
