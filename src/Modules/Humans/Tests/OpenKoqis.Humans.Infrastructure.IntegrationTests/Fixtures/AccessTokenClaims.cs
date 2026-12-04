using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Reads the access a Keycloak access token carries. The signature is not checked: the token comes straight from
/// Keycloak's token endpoint in the same test.
/// </summary>
internal static class AccessTokenClaims
{
    /// <summary>
    /// Every role of the client <paramref name="clientId"/> in the token's <c>resource_access</c> claim.
    /// </summary>
    public static IReadOnlySet<string> ClientRoles(string accessToken, string clientId = KeycloakAdmin.ClientId)
    {
        var token = new JsonWebToken(accessToken);

        if (!token.TryGetPayloadValue<JsonElement>("resource_access", out var resourceAccess) ||
            !resourceAccess.TryGetProperty(clientId, out var client) ||
            !client.TryGetProperty("roles", out var roles))
            return new HashSet<string>();

        return roles.EnumerateArray().Select(r => r.GetString()!).ToHashSet();
    }

    /// <summary>
    /// The accesses the token carries for OpenKoqis: the entries of <see cref="ClientRoles"/> written as
    /// <c>resource:permission</c>.
    /// </summary>
    public static IReadOnlySet<string> Accesses(string accessToken)
        => ClientRoles(accessToken).Where(r => r.Contains(':')).ToHashSet();
}
