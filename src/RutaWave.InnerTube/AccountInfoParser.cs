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
        JsonNode? header = json["actions"]?[0]?["openPopupAction"]?["popup"]?["multiPageMenuRenderer"]?["header"]?["activeAccountHeaderRenderer"];
        string? name = InnerTubeJson.Text(header?["accountName"]);
        if (name is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return new AccountInfo(
            Name: name,
            Handle: InnerTubeJson.Text(header?["channelHandle"]),
            AvatarUrl: InnerTubeJson.LastThumbnailUri(header?["accountPhoto"]));
    }
}
