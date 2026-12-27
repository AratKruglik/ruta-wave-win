using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses <see cref="AccountSwitcher"/> from a <c>GET /getAccountSwitcherEndpoint</c> response.
/// </summary>
public static class AccountSwitcherParser
{
    /// <summary>
    /// Personal profile first, then channels in a stable order (array order, then sorted object keys).
    /// Items of other Google accounts (<c>authuser != 0</c>) and ambiguous items are dropped, never guessed.
    /// </summary>
    public static AccountSwitcher ParseAccountSwitcher(JsonNode json)
    {
        List<JsonNode> items = [];
        CollectValuesForKey(json, "accountItem", items);

        List<AccountIdentity> all = [];
        foreach (JsonNode item in items)
        {
            if (ParseIdentity(item) is { } identity)
            {
                all.Add(identity);
            }
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        List<AccountIdentity> unique = all.Where(id => seen.Add(id.Id)).ToList();
        List<AccountIdentity> ordered =
        [
            .. unique.Where(id => id.PageId is null),
            .. unique.Where(id => id.PageId is not null),
        ];

        return new AccountSwitcher(
            Identities: new EquatableList<AccountIdentity>(ordered),
            IsComplete: all.Count == items.Count);
    }

    private static AccountIdentity? ParseIdentity(JsonNode json)
    {
        string? name = InnerTubeJson.Text(json["accountName"]);
        if (name is null)
        {
            return null;
        }

        List<JsonNode> urlNodes = [];
        CollectValuesForKey(json, "signinUrl", urlNodes);

        List<Dictionary<string, string?>> parsedQueries = [];
        foreach (JsonNode node in urlNodes)
        {
            if (node is not JsonValue value || !value.TryGetValue(out string? rawUrl) || string.IsNullOrEmpty(rawUrl))
            {
                continue;
            }

            Dictionary<string, string?>? query = ParseQueryString(rawUrl);
            if (query is null)
            {
                return null;
            }

            parsedQueries.Add(query);
        }

        if (parsedQueries.Count == 0 || parsedQueries.Count != urlNodes.Count)
        {
            return null;
        }

        HashSet<string?> authUsers = parsedQueries
            .Select(q => q.GetValueOrDefault("authuser"))
            .ToHashSet(StringComparer.Ordinal);

        if (authUsers.Count != 1 || !authUsers.Contains("0"))
        {
            return null;
        }

        HashSet<string?> pageIds = parsedQueries
            .Select(q => q.GetValueOrDefault("pageid"))
            .ToHashSet(StringComparer.Ordinal);

        List<JsonNode> tokenNodes = [];
        CollectValuesForKey(json, "pageIdToken", tokenNodes);
        bool hasToken = tokenNodes.Count > 0;

        string? pageId = null;
        if (!(pageIds.Count == 1 && pageIds.Contains(null)))
        {
            if (pageIds.Count != 1)
            {
                return null;
            }

            string? candidate = pageIds.First();
            if (candidate is null || !SelectedChannel.IsValid(candidate))
            {
                return null;
            }

            pageId = candidate;
        }
        else if (hasToken)
        {
            return null;
        }

        return new AccountIdentity(
            Name: name,
            AvatarUrl: InnerTubeJson.LastThumbnailUri(json["accountPhoto"]),
            PageId: pageId);
    }

    private static Dictionary<string, string?>? ParseQueryString(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.RelativeOrAbsolute, out _))
        {
            return null;
        }

        Dictionary<string, string?> result = new(StringComparer.Ordinal);
        int queryIndex = rawUrl.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex < 0)
        {
            return result;
        }

        string query = rawUrl[(queryIndex + 1)..];
        int fragmentIndex = query.IndexOf('#', StringComparison.Ordinal);
        if (fragmentIndex >= 0)
        {
            query = query[..fragmentIndex];
        }

        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=', StringComparison.Ordinal);
            string key;
            string? val;
            if (eq >= 0)
            {
                key = Uri.UnescapeDataString(pair[..eq].Replace('+', ' '));
                val = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            }
            else
            {
                key = Uri.UnescapeDataString(pair.Replace('+', ' '));
                val = null;
            }

            result.TryAdd(key, val);
        }

        return result;
    }

    private static void CollectValuesForKey(JsonNode node, string key, List<JsonNode> results)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj.TryGetPropertyValue(key, out JsonNode? direct) && direct is not null)
                {
                    results.Add(direct);
                }

                // Sorted keys: dictionary order must stay deterministic.
                foreach (string childKey in obj.Select(kvp => kvp.Key).Order(StringComparer.Ordinal))
                {
                    if (obj[childKey] is { } child)
                    {
                        CollectValuesForKey(child, key, results);
                    }
                }

                break;

            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    if (item is not null)
                    {
                        CollectValuesForKey(item, key, results);
                    }
                }

                break;
        }
    }
}
