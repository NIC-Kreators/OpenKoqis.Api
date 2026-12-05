using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenKoqis.Humans.Infrastructure.Keycloak;

/// <summary>
/// JSON settings for Keycloak's REST bodies: camelCase names, absent values omitted.
/// </summary>
internal static class KeycloakJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/// <summary>
/// The parts of a Keycloak user that the module reads.
/// </summary>
internal sealed record KeycloakUser(string Id, string? Username, string? Email, bool Enabled);

/// <summary>
/// A Keycloak role, as listed or sent when changing mappings and composites; Keycloak resolves it by <see cref="Id"/>.
/// </summary>
internal sealed record KeycloakRole(string Id, string Name);

/// <summary>
/// The token endpoint's response; the refresh token is absent when the realm does not issue one.
/// </summary>
internal sealed record KeycloakTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

/// <summary>
/// The OAuth error body of the token endpoints.
/// </summary>
internal sealed record KeycloakOAuthError(
    string? Error,
    [property: JsonPropertyName("error_description")] string? ErrorDescription);
