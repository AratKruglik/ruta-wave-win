namespace RutaWave.Music.SharedKernel;

public readonly record struct ChannelId
{
    private readonly string? _rawValue;

    public string RawValue => _rawValue ?? string.Empty;

    private ChannelId(string rawValue) => _rawValue = rawValue;

    public static bool TryCreate(string? rawValue, out ChannelId id)
    {
        if (IdValidation.IsValid(rawValue))
        {
            id = new ChannelId(rawValue!);
            return true;
        }

        id = default;
        return false;
    }

    /// <summary>Creates a validated <see cref="ChannelId"/> for known constants or fixtures.</summary>
    public static ChannelId Create(string rawValue)
    {
        if (!TryCreate(rawValue, out ChannelId id))
        {
            throw new ArgumentException($"Invalid channel id: {rawValue}", nameof(rawValue));
        }

        return id;
    }

    public override string ToString() => RawValue;
}
