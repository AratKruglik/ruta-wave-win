using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Presentation.Library;
using Xunit;

namespace RutaWave.Presentation.Tests.Library;

public sealed class NewPlaylistDraftTests
{
    public static TheoryData<string, bool> Titles { get; } = new()
    {
        { "", false },
        { "   \n", false },
        { "A", true },
        { "  A  ", true },
        { new string('a', 150), true },
        { new string('a', 151), false },
        { string.Concat(Enumerable.Repeat("👨‍👩‍👧", 150)), true },
        { string.Concat(Enumerable.Repeat("👨‍👩‍👧", 151)), false },
    };

    [Theory]
    [MemberData(nameof(Titles))]
    public void TitleBoundaries(string title, bool isValid) => Assert.Equal(isValid, new NewPlaylistDraft(title).IsValid);

    [Fact]
    public void DefaultsToPrivate() => Assert.Equal(PlaylistPrivacy.Private, new NewPlaylistDraft().Privacy);

    [Fact]
    public void StartsWithoutSongs() => Assert.Empty(new NewPlaylistDraft().VideoIds);

    [Fact]
    public void EditsListOnlyChangedFields()
    {
        NewPlaylistDraft original = new("A", "d");
        Assert.Empty(original.EditsFrom(original));
        NewPlaylistDraft changed = original with { Title = "  B  ", Description = "" };
        Assert.Equal([new PlaylistEdit.Rename("B"), new PlaylistEdit.SetDescription("")], changed.EditsFrom(original));
        changed = changed with { Privacy = PlaylistPrivacy.Unlisted };
        Assert.Equal(new PlaylistEdit.SetPrivacy(PlaylistPrivacy.Unlisted), changed.EditsFrom(original)[^1]);
    }
}
