namespace RutaWave.Music.SharedKernel;

public readonly record struct VideoId
{
    private readonly string? _rawValue;

    public string RawValue => _rawValue ?? string.Empty;

    private VideoId(string rawValue) => _rawValue = rawValue;

    public static bool TryCreate(string? rawValue, out VideoId id)
    {
        if (IdValidation.IsValid(rawValue))
        {
            id = new VideoId(rawValue!);
            return true;
        }

        id = default;
        return false;
    }

    /// <summary>Creates a validated <see cref="VideoId"/> for known constants or fixtures.</summary>
    public static VideoId Create(string rawValue)
    {
        if (!TryCreate(rawValue, out VideoId id))
        {
            throw new ArgumentException($"Invalid video id: {rawValue}", nameof(rawValue));
        }

        return id;
    }

    public override string ToString() => RawValue;
}
