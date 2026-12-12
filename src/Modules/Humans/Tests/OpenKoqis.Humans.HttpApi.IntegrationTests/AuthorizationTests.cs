using System.Net;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

public sealed class AuthorizationTests : HumansApiTest
{
    [Test]
    public async Task UserWithReadRole_CanListUsersButNothingElse()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();

        var role = await CreateRoleAsync(root, "user:read");
        var login = Names.UniqueLogin();
        var created = await CreateUserResponseAsync(root, login, roleId: role["id"]!.GetValue<Guid>());
        await host.AcceptInviteAndSetPasswordAsync(created["invite"]!, Names.Password);

        using var client = await host.CreateSignedInClientAsync(login, Names.Password);

        using var users = await client.GetAsync($"{Api}/users");
        await users.AssertStatusAsync(HttpStatusCode.OK);

        using var roles = await client.GetAsync($"{Api}/roles");
        await roles.AssertStatusAsync(HttpStatusCode.Forbidden);

        using var create = await client.PostAsJsonAsync($"{Api}/users", new
        {
            login = Names.UniqueLogin(),
            fullName = "Ivan Ivanov",
            dedicatedAccess = new[] { "user:read" },
        });
        await create.AssertStatusAsync(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Grantor_CannotGrantAccessItDoesNotHold()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();

        var login = Names.UniqueLogin();
        var created = await CreateUserResponseAsync(root, login, dedicatedAccess: ["user:create,grant", "user:read"]);
        await host.AcceptInviteAndSetPasswordAsync(created["invite"]!, Names.Password);

        using var client = await host.CreateSignedInClientAsync(login, Names.Password);

        using var escalation = await client.PostAsJsonAsync($"{Api}/users", new
        {
            login = Names.UniqueLogin(),
            fullName = "Ivan Ivanov",
            dedicatedAccess = new[] { "*:*" },
        });
        await escalation.AssertProblemAsync(HttpStatusCode.Forbidden, "Caller.AccessNotCovered");

        using var covered = await client.PostAsJsonAsync($"{Api}/users", new
        {
            login = Names.UniqueLogin(),
            fullName = "Ivan Ivanov",
            dedicatedAccess = new[] { "user:read" },
        });
        await covered.AssertStatusAsync(HttpStatusCode.Created);
    }
}
