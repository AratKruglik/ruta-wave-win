using Microsoft.UI.Xaml;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Components;

/// <summary>What the cards and rows of a page ask about playback, and where their clicks go.</summary>
internal interface IItemHost
{
    /// <summary>Playback, a rating or the selection changed; the shown items read everything again.</summary>
    event EventHandler? Changed;

    IStrings Strings { get; }

    bool IsSignedIn { get; }

    bool IsPaused { get; }

    bool IsPlaying(MusicItem item);

    /// <summary>The item is starting.</summary>
    bool IsPending(MusicItem item);

    Rating? RatingOf(Track track);

    /// <summary><see langword="null"/> where rows cannot be selected.</summary>
    bool? IsSelected(Track track);

    void Play(MusicItem item);

    void StartRadio(Track track);

    void StartRadio(MusicItem item);

    void Shuffle(MusicItem item);

    /// <summary>Returns <see langword="false"/> for a guest, after asking at <paramref name="anchor"/> to sign in.</summary>
    /// <param name="anchor">The control of the account-only action.</param>
    /// <param name="reasonKey">A <see cref="StringKeys"/> key.</param>
    bool AllowsAccountAction(FrameworkElement anchor, string reasonKey);

    /// <summary>Opens the item's page, or plays an item without one.</summary>
    void Activate(MusicItem item);

    void Open(BrowseTarget target);

    void Rate(FrameworkElement anchor, Track track, Rating rating);

    void ToggleSelection(Track track);

    void ShowMenu(FrameworkElement anchor, MusicItem item);
}
