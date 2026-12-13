using Microsoft.AspNetCore.Http;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

/// <summary>
/// Forwards strictly the external OIDC callback path (<c>/self-service/methods/oidc/callback/{provider}</c>)
/// to the internal Ory Kratos Public API. No other Kratos endpoint is ever exposed.
/// </summary>
public sealed class KratosOidcCallbackProxy(IHttpClientFactory httpClientFactory)
{
    /// <summary>
    /// Forwards the incoming external OIDC callback request for <paramref name="provider"/> to internal Kratos
    /// and relays its cookies, redirect, or content response back to the caller.
    /// </summary>
    public async Task<IResult> ForwardAsync(string provider, HttpContext httpContext, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var targetPath = $"self-service/methods/oidc/callback/{Uri.EscapeDataString(provider)}{httpContext.Request.QueryString}";

        using var forwardRequest = new HttpRequestMessage(new HttpMethod(httpContext.Request.Method), targetPath);
        if (httpContext.Request.Headers.TryGetValue("Cookie", out var cookieHeader))
            forwardRequest.Headers.TryAddWithoutValidation("Cookie", cookieHeader.ToString());

        if (HttpMethods.IsPost(httpContext.Request.Method))
        {
            using var ms = new MemoryStream();
            await httpContext.Request.Body.CopyToAsync(ms, ct);
            forwardRequest.Content = new ByteArrayContent(ms.ToArray());
            if (!string.IsNullOrWhiteSpace(httpContext.Request.ContentType))
                forwardRequest.Content.Headers.TryAddWithoutValidation("Content-Type", httpContext.Request.ContentType);
        }

        using var response = await client.SendAsync(forwardRequest, ct);

        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var cookie in setCookies)
                httpContext.Response.Headers.Append("Set-Cookie", cookie);
        }

        if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is not null)
            return Results.Redirect(response.Headers.Location.ToString());

        var body = await response.Content.ReadAsStringAsync(ct);
        return Results.Content(
            body,
            response.Content.Headers.ContentType?.ToString() ?? "application/json",
            statusCode: (int)response.StatusCode);
    }
}
