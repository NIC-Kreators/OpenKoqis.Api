using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenKoqis.Humans.Testing;

/// <summary>
/// Direct client to Kratos's Public/Admin APIs and Mailpit for arranging and asserting test state
/// independently of the production code under test.
/// </summary>
public sealed partial class KratosTestAdmin(Uri publicUrl, Uri adminUrl, Uri mailpitUrl) : IDisposable
{
    private readonly HttpClient _public = new() { BaseAddress = EnsureTrailingSlash(publicUrl) };
    private readonly HttpClient _admin = new() { BaseAddress = EnsureTrailingSlash(adminUrl) };
    private readonly HttpClient _mailpit = new() { BaseAddress = EnsureTrailingSlash(mailpitUrl) };

    public async Task<string> CreateIdentityAsync(
        string login,
        string? password = null,
        string? email = null,
        bool isEnabled = true,
        CancellationToken ct = default)
    {
        var traits = new Dictionary<string, object?> { ["login"] = login };
        if (email is not null)
            traits["email"] = email;
        else if (login.Contains('@'))
            traits["email"] = login;

        object body = password is null
            ? new
            {
                schema_id = "default",
                state = isEnabled ? "active" : "inactive",
                traits,
            }
            : new
            {
                schema_id = "default",
                state = isEnabled ? "active" : "inactive",
                traits,
                credentials = new
                {
                    password = new
                    {
                        config = new { password },
                    },
                },
            };

        using var response = await _admin.PostAsJsonAsync("admin/identities", body, ct);
        response.EnsureSuccessStatusCode();

        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
        return json["id"]!.GetValue<string>();
    }

    public async Task<string> SignInWithPasswordAsync(string login, string password, CancellationToken ct = default)
    {
        using var initResp = await _public.GetAsync("self-service/login/api", ct);
        initResp.EnsureSuccessStatusCode();
        var flowId = JsonNode.Parse(await initResp.Content.ReadAsStringAsync(ct))!["id"]!.GetValue<string>();

        using var submitResp = await _public.PostAsJsonAsync(
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new { method = "password", identifier = login, password },
            ct);
        submitResp.EnsureSuccessStatusCode();

        var json = JsonNode.Parse(await submitResp.Content.ReadAsStringAsync(ct))!;
        return json["session_token"]!.GetValue<string>();
    }

    public async Task<JsonNode?> GetIdentityAsync(string identityId, CancellationToken ct = default)
    {
        using var response = await _admin.GetAsync($"admin/identities/{Uri.EscapeDataString(identityId)}", ct);
        if (!response.IsSuccessStatusCode)
            return null;

        return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
    }

    public async Task DeleteIdentityAsync(string identityId, CancellationToken ct = default)
    {
        using var response = await _admin.DeleteAsync($"admin/identities/{Uri.EscapeDataString(identityId)}", ct);
    }

    public async Task ClearMailpitAsync(CancellationToken ct = default)
    {
        using var response = await _mailpit.DeleteAsync("api/v1/messages", ct);
    }

    public async Task<string> WaitForEmailCodeAsync(string recipientEmail, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var listResp = await _mailpit.GetAsync("api/v1/messages", ct);
            if (listResp.IsSuccessStatusCode)
            {
                var list = JsonNode.Parse(await listResp.Content.ReadAsStringAsync(ct));
                foreach (var msg in list?["messages"]?.AsArray() ?? [])
                {
                    var toList = msg?["To"]?.AsArray();
                    var matches = toList?.Any(t =>
                        string.Equals(t?["Address"]?.GetValue<string>(), recipientEmail, StringComparison.OrdinalIgnoreCase)) == true;

                    if (!matches)
                        continue;

                    var id = msg?["ID"]?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(id))
                        continue;

                    using var detailResp = await _mailpit.GetAsync($"api/v1/message/{Uri.EscapeDataString(id)}", ct);
                    if (!detailResp.IsSuccessStatusCode)
                        continue;

                    var text = JsonNode.Parse(await detailResp.Content.ReadAsStringAsync(ct))?["Text"]?.GetValue<string>() ?? string.Empty;
                    var match = SixDigitCodeRegex().Match(text);
                    if (match.Success)
                        return match.Groups[1].Value;
                }
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException($"Timed out waiting for a 6-digit code email to {recipientEmail} in Mailpit.");
    }

    public void Dispose()
    {
        _public.Dispose();
        _admin.Dispose();
        _mailpit.Dispose();
    }

    private static Uri EnsureTrailingSlash(Uri uri)
    {
        var builder = new UriBuilder(uri) { Path = uri.AbsolutePath.TrimEnd('/') + "/" };
        return builder.Uri;
    }

    [GeneratedRegex(@"\b(\d{6})\b")]
    private static partial Regex SixDigitCodeRegex();
}
