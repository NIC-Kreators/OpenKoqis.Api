using System.ComponentModel.DataAnnotations;

namespace OpenKoqis.Humans.Infrastructure.Keycloak;

/// <summary>
/// Connection settings of the Keycloak realm, bound from the <see cref="SectionName"/> section.
/// </summary>
public sealed record KeycloakOptions
{
    public const string SectionName = "Humans:Keycloak";

    /// <summary>
    /// Keycloak root address, e.g. <c>http://localhost:8080</c>.
    /// </summary>
    [Required]
    public Uri BaseUrl { get; init; } = null!;

    /// <summary>
    /// The realm users live in.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Realm { get; init; } = string.Empty;

    /// <summary>
    /// The confidential client OpenKoqis authenticates as, both for its service account and for user tokens.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string ClientId { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string ClientSecret { get; init; } = string.Empty;
}
