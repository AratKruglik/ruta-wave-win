namespace RutaWave.Music.SharedKernel;

public readonly record struct BrowseId
{
    private readonly string? _rawValue;

    public string RawValue => _rawValue ?? string.Empty;

    private BrowseId(string rawValue) => _rawValue = rawValue;

    public static bool TryCreate(string? rawValue, out BrowseId id)
    {
        if (IdValidation.IsValid(rawValue))
        {
            id = new BrowseId(rawValue!);
            return true;
        }

        id = default;
        return false;
    }

    /// <summary>Creates a validated <see cref="BrowseId"/> for known constants or fixtures.</summary>
    public static BrowseId Create(string rawValue)
    {
        if (!TryCreate(rawValue, out BrowseId id))
        {
            throw new ArgumentException($"Invalid browse id: {rawValue}", nameof(rawValue));
        }

        return id;
    }

    public override string ToString() => RawValue;
}
