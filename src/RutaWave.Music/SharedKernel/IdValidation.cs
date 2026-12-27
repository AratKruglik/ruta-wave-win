namespace RutaWave.Music.SharedKernel;

/// <summary>
/// One rule for every YouTube identifier: 1 to 64 ASCII letters, digits, <c>-</c> or <c>_</c>.
/// </summary>
internal static class IdValidation
{
    internal static bool IsValid(string? value)
    {
        if (value is null || value.Length is < 1 or > 64)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
