using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

internal static class KratosHttpHelpers
{
    public const string PublicClientName = "Humans.Kratos.Public";
    public const string AdminClientName = "Humans.Kratos.Admin";
    public const string SessionCookiePrefix = "ory_kratos_session=";

    public static async Task<(int StatusCode, JsonNode? Body, HttpResponseMessage Raw)> SendJsonAsync(
        HttpClient client,
        HttpMethod method,
        string relativeUrl,
        object? payload = null,
        string? sessionToken = null,
        string? cookieHeader = null,
        CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, relativeUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (!string.IsNullOrWhiteSpace(sessionToken))
            request.Headers.Add("X-Session-Token", sessionToken);

        if (!string.IsNullOrWhiteSpace(cookieHeader))
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);

        if (payload is not null)
        {
            var json = payload is string raw ? raw : JsonSerializer.Serialize(payload);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);

        JsonNode? node = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                node = JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                node = JsonValue.Create(text);
            }
        }

        return ((int)response.StatusCode, node, response);
    }

    public static bool IsKratosSessionCookie(string credential)
        => credential.StartsWith(SessionCookiePrefix, StringComparison.Ordinal);

    public static (string? SessionToken, string? CookieHeader) SplitCredential(string credential)
        => IsKratosSessionCookie(credential) ? (null, credential) : (credential, null);

    public static string ExtractCookieHeader(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            return string.Empty;

        return string.Join("; ", setCookies.Select(c => c.Split(';', 2)[0]));
    }

    public static IReadOnlyList<string> ExtractSetCookieHeaders(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            return [];

        return [.. setCookies];
    }

    public static string? ExtractKratosSessionCookie(HttpResponseMessage response)
    {
        var header = ExtractCookieHeader(response);
        if (string.IsNullOrWhiteSpace(header))
            return null;

        return header
            .Split("; ", StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(c => c.StartsWith(SessionCookiePrefix, StringComparison.Ordinal));
    }

    public static string? ExtractCsrfToken(JsonNode? body)
    {
        var nodes = body?["ui"]?["nodes"]?.AsArray();
        if (nodes is null)
            return null;

        foreach (var node in nodes)
        {
            if (string.Equals(
                node?["attributes"]?["name"]?.GetValue<string>(),
                "csrf_token",
                StringComparison.OrdinalIgnoreCase))
            {
                return node?["attributes"]?["value"]?.GetValue<string>();
            }
        }

        return null;
    }

    public static string? ExtractUiErrorMessage(JsonNode? body)
    {
        if (body is null)
            return null;

        var uiMessages = body["ui"]?["messages"]?.AsArray();
        if (uiMessages is not null)
        {
            foreach (var msg in uiMessages)
            {
                var text = msg?["text"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(text))
                    return text;
            }
        }

        var nodes = body["ui"]?["nodes"]?.AsArray();
        if (nodes is not null)
        {
            foreach (var node in nodes)
            {
                var nodeMessages = node?["messages"]?.AsArray();
                if (nodeMessages is null)
                    continue;

                foreach (var msg in nodeMessages)
                {
                    var text = msg?["text"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;
                }
            }
        }

        return body["error"]?["reason"]?.GetValue<string>()
            ?? body["error"]?["message"]?.GetValue<string>();
    }
}
