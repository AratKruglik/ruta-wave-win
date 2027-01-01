using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Localization;

public sealed class ResourceStrings : IStrings
{
    private readonly ResourceMap _map;
    private readonly ResourceContext _context;

    public ResourceStrings(ResourceManager manager, ResourceContext context)
    {
        _map = manager.MainResourceMap.GetSubtree("Resources");
        _context = context;

        // Both languages ship the same names, so one string tells which language all of them come from.
        string? language = null;
        Find(StringKeys.SignIn)?.QualifierValues.TryGetValue(KnownResourceQualifierName.Language, out language);
        Culture = CultureInfo.GetCultureInfo(language ?? "en-US");
    }

    public CultureInfo Culture { get; }

    public string GetString(string key) => Find(key)?.ValueAsString ?? key;

    // MRT Core addresses the "Name.one" entry of a .resw file as "Name/one".
    private ResourceCandidate? Find(string key) => _map.TryGetValue(key.Replace('.', '/'), _context);
}
