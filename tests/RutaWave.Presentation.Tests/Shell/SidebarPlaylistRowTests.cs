using RutaWave.Music.Catalog;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>What the macOS <c>PlaylistList</c> shows for each playlist; its view has no tests there.</summary>
public sealed class SidebarPlaylistRowTests
{
    private static readonly Uri Cover = new("https://example.invalid/a.jpg");
    private static readonly Playlist Liked = new(Route.LikedMusicBrowseId, "Server liked", "Someone");
    private static readonly Dictionary<string, Uri> NoCovers = [];

    private static IReadOnlyList<SidebarPlaylistRow> Rows(Dictionary<string, Uri> covers, params Playlist[] playlists) =>
        SidebarPlaylistRow.Of([.. playlists], covers, EntityPages.Strings);

    [Fact]
    public void LikedMusicHasTheAppsOwnWords()
    {
        SidebarPlaylistRow row = Assert.Single(Rows(NoCovers, Liked));
        Assert.Equal(("Liked music", "Auto-generated", true, true), (row.Title, row.Subtitle, row.IsLikedMusic, row.HasCoverSlot));
    }

    [Fact]
    public void RowsHaveNoSlotUntilACoverIsKnown()
    {
        Playlist[] playlists = [Liked, new("VL1", "One", "Ann"), new("VL2", "Two")];
        Assert.Equal([true, false, false], Rows(NoCovers, playlists).Select(row => row.HasCoverSlot));
        IReadOnlyList<SidebarPlaylistRow> covered = Rows(new Dictionary<string, Uri> { ["VL1"] = Cover }, playlists);
        Assert.Equal([true, true, true], covered.Select(row => row.HasCoverSlot));
        Assert.Equal([null, Cover, null], covered.Select(row => row.CoverUrl));
        Assert.Equal(["Auto-generated", "Ann", null], covered.Select(row => row.Subtitle));
    }

    [Fact]
    public void ACoverOfLikedMusicAloneReservesNoSlots() => Assert.Equal(
        [true, false], Rows(NoCovers, Liked with { ThumbnailUrl = Cover }, new Playlist("VL1", "One")).Select(row => row.HasCoverSlot));
}
