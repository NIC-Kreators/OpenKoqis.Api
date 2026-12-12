using System.Net;
using AwesomeAssertions;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

public class VersioningTests : HumansApiTest
{
    [Test]
    public async Task HumansV1Endpoints_ReportSupportedApiVersionsHeader()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();

        using var response = await root.GetAsync($"{Api}/resources");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("1");
    }

    [Test]
    public async Task UnsupportedVersion_OnHumansRoute_ReturnsLocalizedProblemDetails()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();

        using var response = await root.GetAsync("/api/v99/users");

        await response.AssertStatusAsync(HttpStatusCode.NotFound);
        response.Headers.GetValues("api-supported-versions").Should().ContainSingle().Which.Should().Be("1");
        var body = await ReadAsync(response);
        body["code"]!.GetValue<string>().Should().Be("ApiVersion.Unsupported");
    }

    [Test]
    public async Task DiscoveryEndpoint_ReturnsV1AsCurrentActiveVersion()
    {
        await using var host = await StartHostAsync();
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/api/versions");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var body = await ReadAsync(response);
        body["current"]!.GetValue<string>().Should().Be("v1");
        body["versions"]![0]!["version"]!.GetValue<string>().Should().Be("v1");
        body["versions"]![0]!["status"]!.GetValue<string>().Should().Be("active");
    }
}
