using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>Ported from macOS <c>AppTests/PlaceholderShelfTests.swift</c>.</summary>
public sealed class PlaceholderShelfTests
{
    [Theory]
    [InlineData(ShelfLayout.Rows)]
    [InlineData(ShelfLayout.List)]
    public void SongLayoutsGetSongPlaceholders(ShelfLayout layout)
    {
        Shelf shelf = Placeholders.Shelf(layout, count: 4);
        Assert.Equal(4, shelf.Items.Count);
        Assert.All(shelf.Items, item => Assert.Null(Assert.IsType<MusicItem.TrackItem>(item).Value.Rank));
    }

    [Fact]
    public void RankedSongPlaceholdersCarryRank()
    {
        Shelf shelf = Placeholders.Shelf(ShelfLayout.Rows, ranked: true);
        Assert.All(shelf.Items, item => Assert.NotNull(Assert.IsType<MusicItem.TrackItem>(item).Value.Rank));
    }

    [Theory]
    [InlineData(ShelfLayout.Cards)]
    [InlineData(ShelfLayout.Grid)]
    public void CardLayoutsGetAlbumPlaceholders(ShelfLayout layout)
    {
        Shelf shelf = Placeholders.Shelf(layout);
        Assert.All(shelf.Items, item => Assert.IsType<MusicItem.AlbumItem>(item));
    }
}
