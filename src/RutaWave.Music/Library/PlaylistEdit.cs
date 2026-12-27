using System.Globalization;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

public abstract record PlaylistEdit
{
    public const int MaxTitleLength = 150;

    private PlaylistEdit()
    {
    }

    /// <summary>A duplicate of a song already in the playlist is skipped.</summary>
    public sealed record Add(VideoId VideoId) : PlaylistEdit;

    /// <summary><c>SetVideoId</c> is the row's id in the playlist; it is only valid for the account that fetched the playlist.</summary>
    public sealed record Remove(VideoId VideoId, string SetVideoId) : PlaylistEdit;

    /// <summary><c>Before</c> is the <c>setVideoId</c> of the row to move in front of; <see langword="null"/> moves to the end.</summary>
    public sealed record Move(string SetVideoId, string? Before) : PlaylistEdit;

    public sealed record Rename(string Title) : PlaylistEdit;

    public sealed record SetDescription(string Description) : PlaylistEdit;

    public sealed record SetPrivacy(PlaylistPrivacy Privacy) : PlaylistEdit;

    /// <summary>The trimmed title, or <see langword="null"/> when it is empty or longer than 150 characters (grapheme clusters).</summary>
    public static string? ValidTitle(string title)
    {
        string trimmed = title.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        return new StringInfo(trimmed).LengthInTextElements > MaxTitleLength ? null : trimmed;
    }

    /// <summary>Checked before sending; a request with one invalid edit is not sent.</summary>
    public bool IsValid => this switch
    {
        Add => true,
        Remove(_, var setVideoId) => !string.IsNullOrEmpty(setVideoId),
        Move(var setVideoId, var before) => !string.IsNullOrEmpty(setVideoId) && before?.Length != 0,
        Rename(var title) => ValidTitle(title) is not null,
        SetDescription => true,
        SetPrivacy => true,
        _ => false,
    };
}
