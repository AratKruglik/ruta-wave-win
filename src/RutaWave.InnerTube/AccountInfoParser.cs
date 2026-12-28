using System.Text.Json.Nodes;
using RutaWave.Auth;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses <see cref="AccountInfo"/> from an <c>account/account_menu</c> response.
/// </summary>
public static class AccountInfoParser
{
    public static AccountInfo ParseAccountMenu(JsonNode json)
    {
        JsonNode? header = json.Get("actions").At(0).Get("openPopupAction").Get("popup").Get("multiPageMenuRenderer").Get("header").Get("activeAccountHeaderRenderer");
        string? name = InnerTubeJson.Text(header.Get("accountName"));
        if (name is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new AccountInfo(
            Name: name,
            Handle: InnerTubeJson.Text(header.Get("channelHandle")),
            AvatarUrl: InnerTubeJson.LastThumbnailUri(header.Get("accountPhoto")));
    }
}
