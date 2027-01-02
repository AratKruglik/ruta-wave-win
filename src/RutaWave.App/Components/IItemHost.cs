using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>How the menu of an item opens.</summary>
/// <param name="OnHostAction">Carries out what only the list around the item can do, see <see cref="ItemActions.IsHandledByHost"/>.</param>
/// <param name="Position">Where the right click was; <see langword="null"/> for a button and for the keyboard.</param>
internal sealed record MenuRequest(
    ItemPlace? Place = null,
    Action<ItemAction>? OnHostAction = null,
    Point? Position = null,
    FlyoutPlacementMode Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft);

/// <summary>What the cards and rows of a page ask about playback, and where their clicks go.</summary>
internal interface IItemHost
{
    /// <summary>Playback, a rating or the queue lock changed; the shown items read everything again.</summary>
    event EventHandler? Changed;

    IStrings Strings { get; }

    bool IsSignedIn { get; }

    bool IsPaused { get; }

    bool CanEditQueue { get; }

    bool IsPlaying(MusicItem item);

    /// <summary>The item is starting.</summary>
    bool IsPending(MusicItem item);

    Rating? RatingOf(Track track);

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

    void Enqueue(IReadOnlyList<VideoId> songs, bool playNext);

    /// <summary>Opens the list of the user's playlists at the control; asks a guest to sign in.</summary>
    void AddToPlaylist(FrameworkElement anchor, IReadOnlyList<VideoId> songs, Point? position = null);

    /// <summary>The pointer or the focus is on the item, so its menu may follow.</summary>
    void Prepare(MusicItem item);

    void ShowMenu(FrameworkElement anchor, MusicItem item, MenuRequest? request = null);
}
