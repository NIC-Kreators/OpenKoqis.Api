using System.Net;
using System.Text.Json.Nodes;
using OpenKoqis.Humans.Testing;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

/// <summary>
/// Base of every Humans HTTP test: gives access to the containers shared by the test session and helpers to call the
/// API.
/// </summary>
public abstract class HumansApiTest
{
    protected const string Api = "/api/v1";
    protected const string FillerAccess = "identity:read";

    [ClassDataSource<HumansInfrastructureFixture>(Shared = SharedType.PerTestSession)]
    public required HumansInfrastructureFixture Fixture { get; init; }

    protected Task<HumansApiHost> StartHostAsync() => HumansApiHost.StartAsync(Fixture);

    protected static async Task<JsonNode> ReadAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    protected static async Task<JsonNode> PostAsync(HttpClient client, string path, object body, HttpStatusCode expected)
    {
        using var response = await client.PostAsJsonAsync(Api + path, body);
        await response.AssertStatusAsync(expected);
        return await ReadAsync(response);
    }

    protected static Task<JsonNode> CreateRoleAsync(HttpClient root, params string[] accesses)
        => PostAsync(root, "/roles", new { name = Names.UniqueRoleName(), accesses }, HttpStatusCode.Created);

    protected static async Task<JsonNode> CreateUserResponseAsync(
        HttpClient client,
        string login,
        string[]? dedicatedAccess = null,
        Guid? roleId = null)
        => await PostAsync(
            client,
            "/users",
            new
            {
                login,
                fullName = "Ivan Ivanov",
                email = (string?)null,
                phoneNumber = (string?)null,
                roleId,
                dedicatedAccess = dedicatedAccess ?? [FillerAccess],
            },
            HttpStatusCode.Created);

    protected static async Task<JsonNode> CreateUserAsync(
        HttpClient client,
        string login,
        string[]? dedicatedAccess = null,
        Guid? roleId = null)
        => (await CreateUserResponseAsync(client, login, dedicatedAccess, roleId))["user"]!;
}
