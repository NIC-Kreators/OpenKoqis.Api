using System.Net;
using System.Text.Json.Nodes;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

internal static class HttpAssertions
{
    /// <summary>
    /// Asserts the status and, on a mismatch, reports the body.
    /// </summary>
    public static async Task AssertStatusAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(response.StatusCode).IsEqualTo(expected).Because(body);
    }

    /// <summary>
    /// Asserts the status and the <c>code</c> of the problem the response carries.
    /// </summary>
    public static async Task AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        await response.AssertStatusAsync(expected);

        var problem = await response.Content.ReadFromJsonAsync<JsonNode>();
        await Assert.That(problem!["code"]!.GetValue<string>()).IsEqualTo(code);
    }
}
