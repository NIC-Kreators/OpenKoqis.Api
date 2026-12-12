using System.ComponentModel.DataAnnotations;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

/// <summary>
/// Connection and session settings for the internal Ory Kratos gateway.
/// </summary>
public sealed class KratosOptions
{
    public const string SectionName = "Humans:Kratos";

    /// <summary>
    /// Internal base URL of Kratos's Public API (e.g. <c>http://kratos:4433</c>).
    /// </summary>
    [Required]
    public Uri PublicUrl { get; set; } = null!;

    /// <summary>
    /// Internal base URL of Kratos's Admin API (e.g. <c>http://kratos:4434</c>).
    /// </summary>
    [Required]
    public Uri AdminUrl { get; set; } = null!;

    /// <summary>
    /// Name of the HttpOnly opaque session cookie issued to web clients.
    /// </summary>
    [Required]
    public string SessionCookieName { get; set; } = "openkoqis_session";

    /// <summary>
    /// Name of the short-lived HttpOnly cookie tying a browser OIDC redirect to its Garnet exchange state.
    /// </summary>
    [Required]
    public string OidcStateCookieName { get; set; } = "openkoqis_oidc_state";

    /// <summary>
    /// How long an opaque web session mapping stays in Garnet.
    /// </summary>
    public TimeSpan SessionTtl { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How long ephemeral flow state (passkey CSRF/cookies, OIDC exchange codes) stays in Garnet.
    /// </summary>
    public TimeSpan EphemeralFlowTtl { get; set; } = TimeSpan.FromMinutes(15);
}
