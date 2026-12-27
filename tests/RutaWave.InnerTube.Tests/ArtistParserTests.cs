using System.Text;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class ArtistParserTests
{
    [Fact]
    public void HeaderAndSubscribeState()
    {
        ArtistPage artist = ArtistParser.Parse(Fixture.Json("artist"));
        Assert.Equal("Radiohead", artist.Name);
        Assert.NotNull(artist.ThumbnailUrl);
        Assert.Equal("5.47M subscribers", artist.SubscriberCountText);
        Assert.False(artist.IsSubscribed);
        Assert.Equal(ChannelId.Create("UCq19-LqvG35A-30oyAiPiqA"), artist.ChannelId);
        Assert.NotEqual(ChannelId.Create("UCr_iyUANcn9OX_yy9piYoLw"), artist.ChannelId);
        Assert.True(artist.Shuffle?.VideoId is not null || artist.Shuffle?.PlaylistId is not null);
        Assert.StartsWith("RD", artist.Radio?.PlaylistId?.RawValue, StringComparison.Ordinal);
    }

    [Fact]
    public void APodcastAuthorsChannelListsItsVideosAndPlaylists()
    {
        ArtistPage channel = ArtistParser.Parse(Fixture.Json("artist-podcast-channel"));
        Assert.Equal("Бездушне Електро // Soulless Electro", channel.Name);
        Assert.Equal(["Відео", "Списки відтворення"], channel.Shelves.Select(s => s.Title));
        var videos = channel.Shelves[0].Items;
        Assert.NotEmpty(videos);
        Assert.All(videos, item => Assert.True(Assert.IsType<MusicItem.TrackItem>(item).Value.IsVideo));
        List<Playlist> playlists = channel.Shelves[^1].Items.OfType<MusicItem.PlaylistItem>().Select(i => i.Value).ToList();
        Assert.Equal(["Бездушне Електро", "БЭ"], playlists.Select(p => p.Title));
        Assert.Equal("VLPLfYFvazwVhsNHQE2SBXStg0mXtOsbXZCR", playlists[0].BrowseId);
    }

    [Fact]
    public void PodcastChannelIsAnArtistPageWithEpisodeAndShowShelves()
    {
        ArtistPage channel = ArtistParser.Parse(Fixture.Json("podcast-channel"));
        Assert.Equal("fwdays", channel.Name);
        Assert.Equal(ChannelId.Create("UC3NDbeN0Jq_InNAhiJtvHcQ"), channel.ChannelId);
        Assert.False(channel.IsSubscribed);
        Assert.NotNull(channel.SubscriberCountText);
        Assert.Null(channel.Shuffle);
        Assert.Null(channel.Radio);
        Assert.Null(channel.Description);
        Assert.Equal(2, channel.Shelves.Count);
        Shelf episodes = channel.Shelves[0];
        Assert.Equal(3, episodes.Items.Count);
        Assert.All(episodes.Items, item => Assert.IsType<MusicItem.EpisodeItem>(item));
        Assert.Equal("UC3NDbeN0Jq_InNAhiJtvHcQ", episodes.More?.BrowseId);
        Assert.NotNull(episodes.More?.Params);
        Assert.Single(channel.Shelves[1].Items);
        Podcast show = Assert.IsType<MusicItem.PodcastItem>(channel.Shelves[1].Items[0]).Value;
        Assert.Equal("MPSPPLPcgQFk9n9y9kc6MilJKf9EXhe_RbcpAu", show.BrowseId);
    }

    [Fact]
    public void TopSongsIsTheListShelfWithAPlaylistTarget()
    {
        Shelf top = ArtistParser.Parse(Fixture.Json("artist")).Shelves[0];
        Assert.Equal("Top songs", top.Title);
        Assert.Equal(ShelfLayout.List, top.Layout);
        Assert.Equal(2, top.Items.Count);
        Assert.StartsWith("VLOLAK5uy_", top.More?.BrowseId, StringComparison.Ordinal);
        Assert.Equal("ggMCCAI%3D", top.More?.Params);
    }

    [Fact]
    public void ShelvesKeepServerOrderAndTheirMoreTarget()
    {
        var shelves = ArtistParser.Parse(Fixture.Json("artist")).Shelves;
        Assert.Equal(
            ["Top songs", "Albums", "Singles & EPs", "Videos", "Live performances", "Featured on", "Playlists by Radiohead", "Fans might also like"],
            shelves.Select(s => s.Title));
        Dictionary<string, string?> more = shelves
            .Where(s => s.Title is not null)
            .ToDictionary(s => s.Title!, s => s.More?.BrowseId is { Length: >= 4 } id ? id[..4] : s.More?.BrowseId);
        Assert.Equal("MPAD", more["Albums"]);
        Assert.Equal("VLOL", more["Videos"]);
        Assert.Equal("UCr_", more["Live performances"]);
        Assert.Null(shelves.First(s => s.Title == "Featured on").More);
    }

    [Fact]
    public void AboutCarriesDescriptionAndViews()
    {
        ArtistPage artist = ArtistParser.Parse(Fixture.Json("artist"));
        Assert.StartsWith("Radiohead are an English rock band", artist.Description, StringComparison.Ordinal);
        Assert.Equal("5,409,889,352 views", artist.ViewCountText);
    }

    [Fact]
    public void UnknownShelfIsSkipped()
    {
        string text = Encoding.UTF8.GetString(Fixture.Data("artist"))
            .Replace("\"musicCarouselShelfRenderer\"", "\"someFutureShelfRenderer\"", StringComparison.Ordinal);
        ArtistPage artist = ArtistParser.Parse(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(text)));
        Assert.Equal(["Top songs"], artist.Shelves.Select(s => s.Title));
    }

    [Fact]
    public void ShowAllParsesThroughBrowsePage()
    {
        BrowsePage page = BrowseParser.Parse(Fixture.Json("artist-albums"));
        Assert.Single(page.Shelves.Items);
        Assert.Equal(ShelfLayout.Grid, page.Shelves.Items[0].Layout);
        Assert.Equal(3, page.Shelves.Items[0].Items.Count);
    }

    [Fact]
    public void MissingArtistIsNotAvailable()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => ArtistParser.Parse(Fixture.Json("playlist-missing")));
        Assert.Equal(InnerTubeErrorKind.NotAvailable, ex.Kind);
    }
}
