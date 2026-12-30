using System.Globalization;

namespace RutaWave.Presentation.Localization;

public interface IStrings
{
    /// <summary>The language the strings were resolved from, not the Windows regional format.</summary>
    CultureInfo Culture { get; }

    /// <summary>Returns the key itself when there is no such string.</summary>
    string GetString(string key);

    string Format(string key, params object[] args) => string.Format(Culture, GetString(key), args);

    /// <summary><paramref name="count"/> only selects the form; <paramref name="args"/> holds every argument of the text.</summary>
    string Plural(string key, long count, params object[] args) => Format($"{key}.{PluralRules.Form(Culture, count)}", args);
}
