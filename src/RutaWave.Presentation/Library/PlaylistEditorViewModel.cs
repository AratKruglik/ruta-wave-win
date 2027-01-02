using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.Library;

/// <summary>The New playlist and Edit playlist dialogs without their controls. Port of the macOS <c>NewPlaylistSheet</c>.</summary>
public sealed class PlaylistEditorViewModel : ObservableObject
{
    private const int CounterMargin = 20;

    private readonly NewPlaylistDraft _initial;
    private readonly Func<NewPlaylistDraft, Task<bool>> _confirm;

    private PlaylistEditorViewModel(
        NewPlaylistDraft initial, bool showsPrivacy, string heading, string confirmLabel, Func<NewPlaylistDraft, Task<bool>> confirm, IStrings strings)
    {
        _initial = initial;
        _confirm = confirm;
        ShowsPrivacy = showsPrivacy;
        Heading = heading;
        ConfirmLabel = confirmLabel;
        TitleLimitText = strings.Plural(StringKeys.TitlesCanBeUpToCountCharacters, PlaylistEdit.MaxTitleLength, PlaylistEdit.MaxTitleLength);
        Title = initial.Title;
        Description = initial.Description;
        Privacy = initial.Privacy;
    }

    public string Heading { get; }

    public string ConfirmLabel { get; }

    public string TitleLimitText { get; }

    public bool ShowsPrivacy { get; }

    public string Title
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(TitleCounter));
                OnPropertyChanged(nameof(IsTitleTooLong));
                OnPropertyChanged(nameof(CanConfirm));
            }
        }
    }

    public string Description
    {
        get;
        set => SetProperty(ref field, value);
    }

    public PlaylistPrivacy Privacy
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary><see langword="null"/> while the title is well below the limit.</summary>
    public string? TitleCounter => TitleLength >= PlaylistEdit.MaxTitleLength - CounterMargin
        ? string.Create(CultureInfo.InvariantCulture, $"{TitleLength}/{PlaylistEdit.MaxTitleLength}")
        : null;

    public bool IsTitleTooLong => TitleLength > PlaylistEdit.MaxTitleLength;

    public bool IsBusy
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(CanConfirm));
            }
        }
    }

    public bool CanConfirm => !IsBusy && !IsClosed && Draft.IsValid;

    /// <summary>The request went through, so the dialog goes away.</summary>
    public bool IsClosed
    {
        get;
        private set => SetProperty(ref field, value);
    }

    private int TitleLength => new StringInfo(Title.Trim()).LengthInTextElements;

    private NewPlaylistDraft Draft => _initial with { Title = Title, Description = Description, Privacy = Privacy };

    /// <param name="confirm">Tells whether the dialog may close; never throws.</param>
    public static PlaylistEditorViewModel ForNew(NewPlaylistDraft initial, Func<NewPlaylistDraft, Task<bool>> confirm, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return new PlaylistEditorViewModel(
            initial, showsPrivacy: true, strings.GetString(StringKeys.NewPlaylist), strings.GetString(StringKeys.Create), confirm, strings);
    }

    /// <param name="showsPrivacy">False when the server did not say what the privacy is.</param>
    /// <param name="confirm">Tells whether the dialog may close; never throws.</param>
    public static PlaylistEditorViewModel ForEdit(
        NewPlaylistDraft initial, bool showsPrivacy, Func<NewPlaylistDraft, Task<bool>> confirm, IStrings strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return new PlaylistEditorViewModel(
            initial, showsPrivacy, strings.GetString(StringKeys.EditPlaylist), strings.GetString(StringKeys.Save), confirm, strings);
    }

    public async Task ConfirmAsync()
    {
        if (!CanConfirm)
        {
            return;
        }

        IsBusy = true;
        bool isDone = await _confirm(Draft);
        IsClosed = isDone;
        IsBusy = false;
    }
}
