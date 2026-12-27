namespace RutaWave.Music.SharedKernel;

public readonly record struct PlaylistId
{
    private readonly string? _rawValue;

    public string RawValue => _rawValue ?? string.Empty;

    private PlaylistId(string rawValue) => _rawValue = rawValue;

    public static bool TryCreate(string? rawValue, out PlaylistId id)
    {
        if (IdValidation.IsValid(rawValue))
        {
            id = new PlaylistId(rawValue!);
            return true;
        }

        id = default;
        return false;
    }

    /// <summary>Creates a validated <see cref="PlaylistId"/> for known constants or fixtures.</summary>
    public static PlaylistId Create(string rawValue)
    {
        if (!TryCreate(rawValue, out PlaylistId id))
        {
            throw new ArgumentException($"Invalid playlist id: {rawValue}", nameof(rawValue));
        }

        return id;
    }

    public override string ToString() => RawValue;
}
