using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Asp.Versioning;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using OpenKoqis.Shared.HttpApi.OpenApi;
using OpenKoqis.Shared.HttpApi.Routing;
using OpenKoqis.Shared.HttpApi.Versioning;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class ApiVersioningTests
{
    private static readonly ApiVersion V2 = new(2);

    [Test]
    public async Task V1Endpoint_RespondsAndReportsSupportedVersions()
    {
        await using var app = await CreateHostAsync();
        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/api/v1/ping");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("1");
        response.Headers.Contains("api-deprecated-versions").Should().BeFalse();
        (await response.Content.ReadAsStringAsync()).Should().Be("v1-pong");
    }

    [Test]
    public async Task MultiVersionCoexistence_EmitsDeprecationSunsetAndLinkHeadersOnDeprecatedV1Only()
    {
        var deprecatedAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var sunsetAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var migrationGuide = new Uri("https://docs.openkoqis.org/migrations/v1-to-v2");

        IReadOnlyList<ApiVersionDescriptor> versions =
        [
            new(ApiVersions.V1, ApiVersionStatus.Deprecated, deprecatedAt, sunsetAt, migrationGuide),
            new(V2, ApiVersionStatus.Active),
        ];

        await using var app = await CreateHostAsync(versions, mapV2: true);
        using var client = app.GetTestClient();

        using var v1Response = await client.GetAsync("/api/v1/ping");
        v1Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await v1Response.Content.ReadAsStringAsync()).Should().Be("v1-pong");
        v1Response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("2");
        v1Response.Headers.GetValues("api-deprecated-versions").Should().ContainSingle().Which.Should().Be("1");
        v1Response.Headers.Contains("Sunset").Should().BeTrue();
        v1Response.Headers.Contains("Deprecation").Should().BeTrue();
        string.Join(", ", v1Response.Headers.GetValues("Link")).Should().Contain(migrationGuide.AbsoluteUri);

        using var v2Response = await client.GetAsync("/api/v2/ping");
        v2Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await v2Response.Content.ReadAsStringAsync()).Should().Be("v2-pong");
        v2Response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("2");
        v2Response.Headers.GetValues("api-deprecated-versions").Should().ContainSingle().Which.Should().Be("1");
        v2Response.Headers.Contains("Sunset").Should().BeFalse();
        v2Response.Headers.Contains("Deprecation").Should().BeFalse();
    }

    [Test]
    public async Task MapApiVersions_ServesSharedEndpointAcrossMultipleVersions()
    {
        IReadOnlyList<ApiVersionDescriptor> versions =
        [
            new(ApiVersions.V1, ApiVersionStatus.Active),
            new(V2, ApiVersionStatus.Active),
        ];

        await using var app = await CreateHostAsync(versions, mapV2: true);
        using var client = app.GetTestClient();

        using var v1Response = await client.GetAsync("/api/v1/shared");
        using var v2Response = await client.GetAsync("/api/v2/shared");

        v1Response.StatusCode.Should().Be(HttpStatusCode.OK);
        v2Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await v1Response.Content.ReadAsStringAsync()).Should().Be("shared-ok");
        (await v2Response.Content.ReadAsStringAsync()).Should().Be("shared-ok");
    }

    [Test]
    [Arguments("en", "API version '99' is not supported.")]
    [Arguments("ru", "Версия API «99» не поддерживается.")]
    [Arguments("kk", "«99» API нұсқасына қолдау көрсетілмейді.")]
    public async Task UnsupportedVersion_ReturnsLocalizedProblemDetails(string culture, string expectedDetail)
    {
        await using var app = await CreateHostAsync();
        using var client = app.GetTestClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v99/ping");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("1");
        var body = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        body["code"]!.GetValue<string>().Should().Be("ApiVersion.Unsupported");
        body["detail"]!.GetValue<string>().Should().Be(expectedDetail);
        body["errors"]![0]!["code"]!.GetValue<string>().Should().Be("ApiVersion.Unsupported");
        body["errors"]![0]!["description"]!.GetValue<string>().Should().Be(expectedDetail);
    }

    [Test]
    [Arguments("en", "API version 'abc' has an invalid format.")]
    [Arguments("ru", "Версия API «abc» имеет неверный формат.")]
    [Arguments("kk", "«abc» API нұсқасының пішімі жарамсыз.")]
    public async Task InvalidVersionFormat_ReturnsLocalizedBadRequestProblemDetails(string culture, string expectedDetail)
    {
        await using var app = await CreateHostAsync();
        using var client = app.GetTestClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/vabc/ping");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("1");
        var body = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        body["code"]!.GetValue<string>().Should().Be("ApiVersion.Invalid");
        body["detail"]!.GetValue<string>().Should().Be(expectedDetail);
    }

    [Test]
    public async Task UnknownRouteUnderSupportedVersion_ReturnsPlainNotFoundWithoutVersionError()
    {
        await using var app = await CreateHostAsync();
        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/api/v1/does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task DiscoveryEndpoint_ReturnsCurrentAndAdvertisedVersionsMetadata()
    {
        var deprecatedAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var sunsetAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var migrationGuide = new Uri("https://docs.openkoqis.org/migrations/v1-to-v2");

        IReadOnlyList<ApiVersionDescriptor> versions =
        [
            new(ApiVersions.V1, ApiVersionStatus.Deprecated, deprecatedAt, sunsetAt, migrationGuide),
            new(V2, ApiVersionStatus.Active),
        ];

        await using var app = await CreateHostAsync(versions, mapV2: true);
        using var client = app.GetTestClient();

        using var response = await client.GetAsync("/api/versions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<ApiVersionsResponse>();
        payload.Should().NotBeNull();
        payload!.Current.Should().Be("v2");
        payload.Versions.Should().HaveCount(2);
        payload.Versions[0].Should().BeEquivalentTo(new ApiVersionInfoResponse(
            "v1",
            "deprecated",
            deprecatedAt,
            sunsetAt,
            migrationGuide));
        payload.Versions[1].Should().BeEquivalentTo(new ApiVersionInfoResponse(
            "v2",
            "active",
            null,
            null,
            null));
    }

    [Test]
    public async Task OpenApiDocuments_GeneratePerVersionAndExcludeLegacyUnversionedEndpoints()
    {
        var sunsetAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        IReadOnlyList<ApiVersionDescriptor> versions =
        [
            new(ApiVersions.V1, ApiVersionStatus.Deprecated, SunsetAt: sunsetAt),
            new(V2, ApiVersionStatus.Active),
        ];

        await using var app = await CreateHostAsync(versions, mapV2: true);
        using var client = app.GetTestClient();

        using var v1DocResponse = await client.GetAsync("/openapi/v1.json");
        using var v2DocResponse = await client.GetAsync("/openapi/v2.json");

        v1DocResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        v2DocResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var v1Doc = (await v1DocResponse.Content.ReadFromJsonAsync<JsonNode>())!;
        v1Doc["info"]!["version"]!.GetValue<string>().Should().Be("v1");
        v1Doc["info"]!["description"]!.GetValue<string>().Should().Contain("deprecated");
        var v1Paths = v1Doc["paths"]!.AsObject();
        v1Paths.ContainsKey("/api/v1/ping").Should().BeTrue();
        v1Paths.ContainsKey("/api/v1/shared").Should().BeTrue();
        v1Paths.ContainsKey("/api/v2/ping").Should().BeFalse();
        v1Paths.ContainsKey("/api/legacy-bins").Should().BeFalse();
        v1Paths["/api/v1/ping"]!["get"]!["deprecated"]!.GetValue<bool>().Should().BeTrue();

        var v2Doc = (await v2DocResponse.Content.ReadFromJsonAsync<JsonNode>())!;
        v2Doc["info"]!["version"]!.GetValue<string>().Should().Be("v2");
        var v2Paths = v2Doc["paths"]!.AsObject();
        v2Paths.ContainsKey("/api/v2/ping").Should().BeTrue();
        v2Paths.ContainsKey("/api/v2/shared").Should().BeTrue();
        v2Paths.ContainsKey("/api/v1/ping").Should().BeFalse();
        v2Paths.ContainsKey("/api/legacy-bins").Should().BeFalse();
        v2Paths["/api/v2/ping"]!["get"]!["deprecated"].Should().BeNull();
    }

    private static async Task<WebApplication> CreateHostAsync(
        IReadOnlyList<ApiVersionDescriptor>? versions = null,
        bool mapV2 = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();

        builder.Services.AddSharedHttpApiSettings();
        if (versions is not null)
        {
            builder.Services.AddOpenKoqisApiVersioning(versions);
        }

        builder.Services.AddOpenKoqisOpenApi(versions);

        var app = builder.Build();
        app.UseRequestLocalization();
        app.MapOpenApi();
        app.MapApiVersionDiscovery();

        var v1 = app.MapApiV1();
        v1.MapGet("/ping", () => TypedResults.Text("v1-pong")).WithName("PingV1");

        if (mapV2)
        {
            var v2 = app.MapApiVersion(V2);
            v2.MapGet("/ping", () => TypedResults.Text("v2-pong")).WithName("PingV2");

            var shared = app.MapApiVersions(ApiVersions.V1, V2);
            shared.MapGet("/shared", () => TypedResults.Text("shared-ok")).WithName("SharedEndpoint");
        }

        // Unversioned endpoint simulating a legacy MVC controller — must not leak into versioned OpenAPI docs.
        app.MapGet("/api/legacy-bins", () => TypedResults.Text("legacy")).WithName("LegacyBins");

        await app.StartAsync();
        return app;
    }
}
