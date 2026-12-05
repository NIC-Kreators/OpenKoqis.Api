using System.Net.Http.Headers;
using Microsoft.Extensions.Options;

namespace OpenKoqis.Humans.Infrastructure.Keycloak;

/// <summary>
/// Holds the service-account access token of the module's client. The token is reused until shortly before it
/// expires and renewed by one caller at a time. Registered as a singleton because HTTP handler instances are recycled.
/// </summary>
internal sealed class KeycloakServiceToken(IHttpClientFactory httpClientFactory, IOptions<KeycloakOptions> options) : IDisposable
{
    public const string HttpClientName = "keycloak-service-token";

    private static readonly TimeSpan _margin = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _renewal = new(1, 1);
    private CachedToken? _cached;

    /// <summary>
    /// Returns a service-account access token valid for at least the next 30 seconds.
    /// </summary>
    public async Task<string> GetAsync(CancellationToken ct)
    {
        if (TryGetCached(out var cached))
            return cached;

        await _renewal.WaitAsync(ct);

        try
        {
            if (TryGetCached(out cached))
                return cached;

            return await RenewAsync(ct);
        }
        finally
        {
            _renewal.Release();
        }
    }

    public void Dispose() => _renewal.Dispose();

    private bool TryGetCached(out string token)
    {
        var current = Volatile.Read(ref _cached);
        token = current?.Value ?? string.Empty;

        return current is not null && DateTimeOffset.UtcNow < current.ValidUntil;
    }

    private async Task<string> RenewAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var http = httpClientFactory.CreateClient(HttpClientName);

        using var response = await http.PostAsync(
            $"realms/{Uri.EscapeDataString(settings.Realm)}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
            }),
            ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"Keycloak refused the service-account token request with {(int)response.StatusCode}: {body}",
                inner: null,
                response.StatusCode);
        }

        var token = await response.Content.ReadFromJsonAsync<KeycloakTokenResponse>(KeycloakJson.Options, ct)
            ?? throw new HttpRequestException("Keycloak returned an empty service-account token response.");

        Volatile.Write(
            ref _cached,
            new CachedToken(token.AccessToken, DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn) - _margin));

        return token.AccessToken;
    }

    /// <summary>
    /// A token and the moment it stops being reused, swapped as one reference so readers never see a mix of two.
    /// </summary>
    private sealed record CachedToken(string Value, DateTimeOffset ValidUntil);
}

/// <summary>
/// Adds the service-account bearer token to calls to the Admin REST API. The realm's OIDC endpoints, which carry
/// user credentials and tokens, are sent as they are.
/// </summary>
internal sealed class KeycloakServiceTokenHandler(KeycloakServiceToken serviceToken) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri?.AbsolutePath.Contains("/admin/realms/", StringComparison.Ordinal) == true)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await serviceToken.GetAsync(ct));

        return await base.SendAsync(request, ct);
    }
}
