using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Tests.Entity;
using Xunit;

namespace RutaWave.Presentation.Tests.Library;

/// <summary>The rules inside the macOS <c>NewPlaylistSheet</c> and its two callers, which have no tests there.</summary>
public sealed class PlaylistEditorViewModelTests
{
    private readonly List<NewPlaylistDraft> _sent = [];
    private TaskCompletionSource<bool> _answer = new();

    private PlaylistEditorViewModel Editor(NewPlaylistDraft? initial = null)
    {
        PlaylistEditorViewModel editor = PlaylistEditorViewModel.ForNew(initial ?? new NewPlaylistDraft(), Send, EntityPages.Strings);
        return editor;
    }

    private Task<bool> Send(NewPlaylistDraft draft)
    {
        _sent.Add(draft);
        return _answer.Task;
    }

    [Fact]
    public void TheWordsFollowThePurpose()
    {
        PlaylistEditorViewModel created = Editor();
        Assert.Equal(("New playlist", "Create", true), (created.Heading, created.ConfirmLabel, created.ShowsPrivacy));
        PlaylistEditorViewModel edited = PlaylistEditorViewModel.ForEdit(
            new NewPlaylistDraft("Mine", "d", PlaylistPrivacy.Public), showsPrivacy: false, Send, EntityPages.Strings);
        Assert.Equal(("Edit playlist", "Save", false), (edited.Heading, edited.ConfirmLabel, edited.ShowsPrivacy));
        Assert.Equal(("Mine", "d", PlaylistPrivacy.Public), (edited.Title, edited.Description, edited.Privacy));
    }

    [Fact]
    public void ABlankTitleCannotBeConfirmed()
    {
        PlaylistEditorViewModel editor = Editor();
        Assert.False(editor.CanConfirm);
        editor.Title = "   ";
        Assert.False(editor.CanConfirm);
        editor.Title = " Road trip ";
        Assert.True(editor.CanConfirm);
    }

    [Theory]
    [InlineData(129, null, false, true)]
    [InlineData(130, "130/150", false, true)]
    [InlineData(150, "150/150", false, true)]
    [InlineData(151, "151/150", true, false)]
    public void TheCounterShowsNearTheLimit(int length, string? counter, bool isTooLong, bool canConfirm)
    {
        PlaylistEditorViewModel editor = Editor();
        editor.Title = new string('a', length);
        Assert.Equal((counter, isTooLong, canConfirm), (editor.TitleCounter, editor.IsTitleTooLong, editor.CanConfirm));
        Assert.Equal("Titles can be up to 150 characters.", editor.TitleLimitText);
    }

    [Fact]
    public void TheCounterCountsWhatTheUserSees()
    {
        PlaylistEditorViewModel editor = Editor();
        editor.Title = string.Concat(Enumerable.Repeat("👩‍👩‍👧", 130)) + "  ";
        Assert.Equal("130/150", editor.TitleCounter);
    }

    [Fact]
    public async Task ConfirmingSendsTheDraftOnceAndClosesOnSuccess()
    {
        PlaylistEditorViewModel editor = Editor(new NewPlaylistDraft(VideoIds: [VideoId.Create("v")]));
        editor.Title = "Mix";
        editor.Description = "d";
        editor.Privacy = PlaylistPrivacy.Unlisted;
        Task first = editor.ConfirmAsync();
        Assert.True(editor.IsBusy);
        Assert.False(editor.CanConfirm);
        await editor.ConfirmAsync();
        Assert.Equal([new NewPlaylistDraft("Mix", "d", PlaylistPrivacy.Unlisted, [VideoId.Create("v")])], _sent);
        _answer.SetResult(true);
        await first;
        Assert.True(editor.IsClosed);
    }

    [Fact]
    public async Task AFailureKeepsTheDialogForAnotherTry()
    {
        PlaylistEditorViewModel editor = Editor(new NewPlaylistDraft("Mix"));
        Task first = editor.ConfirmAsync();
        _answer.SetResult(false);
        await first;
        Assert.False(editor.IsClosed);
        Assert.True(editor.CanConfirm);
        _answer = new TaskCompletionSource<bool>();
        Task second = editor.ConfirmAsync();
        _answer.SetResult(true);
        await second;
        Assert.True(editor.IsClosed);
        Assert.Equal(2, _sent.Count);
    }
}
