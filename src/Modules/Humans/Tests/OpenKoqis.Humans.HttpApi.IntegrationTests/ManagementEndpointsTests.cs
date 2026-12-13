using System.Net;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

public sealed class ManagementEndpointsTests : HumansApiTest
{
    [Test]
    public async Task Users_CanBeListedAndFetched()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var login = Names.UniqueLogin();
        var user = await CreateUserAsync(root, login, dedicatedAccess: ["user:read"]);
        var id = user["id"]!.GetValue<Guid>();

        using var list = await root.GetAsync($"{Api}/users?search={login}");
        await list.AssertStatusAsync(HttpStatusCode.OK);
        var page = await ReadAsync(list);
        await Assert.That(page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>())).Contains(id);

        using var single = await root.GetAsync($"{Api}/users/{id}");
        await single.AssertStatusAsync(HttpStatusCode.OK);
        var fetched = await ReadAsync(single);
        await Assert.That(fetched["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(fetched["isRoot"]!.GetValue<bool>()).IsFalse();
    }

    [Test]
    public async Task UpdateProfile_ChangesNameAndEmail()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var user = await CreateUserAsync(root, Names.UniqueLogin());
        var email = Names.UniqueEmail();

        using var response = await root.PutAsJsonAsync(
            $"{Api}/users/{user["id"]!.GetValue<Guid>()}/profile",
            new { fullName = "Petr Petrov", email, phoneNumber = (string?)null });

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var updated = await ReadAsync(response);
        await Assert.That(updated["fullName"]!.GetValue<string>()).IsEqualTo("Petr Petrov");
        await Assert.That(updated["email"]!.GetValue<string>()).IsEqualTo(email);
    }

    [Test]
    public async Task UpdateAccess_ReplacesRoleAndDedicatedAccess()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var user = await CreateUserAsync(root, Names.UniqueLogin(), dedicatedAccess: ["user:read"]);
        var role = await CreateRoleAsync(root, "role:read");
        var roleId = role["id"]!.GetValue<Guid>();

        using var response = await root.PutAsJsonAsync(
            $"{Api}/users/{user["id"]!.GetValue<Guid>()}/access",
            new { roleId, dedicatedAccess = new[] { "identity:read" } });

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var updated = await ReadAsync(response);
        await Assert.That(updated["roleId"]!.GetValue<Guid>()).IsEqualTo(roleId);
        await Assert.That(updated["dedicatedAccess"]!.AsArray().Select(a => a!.GetValue<string>()))
            .IsEquivalentTo(["identity:read"]);
    }

    [Test]
    public async Task DeleteUser_ThenRestore_TogglesDeletion()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var user = await CreateUserAsync(root, Names.UniqueLogin());
        var id = user["id"]!.GetValue<Guid>();

        using var delete = await root.DeleteAsync($"{Api}/users/{id}");
        await delete.AssertStatusAsync(HttpStatusCode.NoContent);

        using var deleted = await root.GetAsync($"{Api}/users/{id}");
        await Assert.That((await ReadAsync(deleted))["deletedAt"]).IsNotNull();

        using var restore = await root.PostAsync($"{Api}/users/{id}/restore", content: null);
        await restore.AssertStatusAsync(HttpStatusCode.OK);
        await Assert.That((await ReadAsync(restore))["deletedAt"]).IsNull();
    }

    [Test]
    public async Task Identities_AreSearchableByLogin()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var login = Names.UniqueLogin();
        await CreateUserAsync(root, login);

        using var response = await root.GetAsync($"{Api}/identities?term={login}");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var identity = (await ReadAsync(response))["items"]!.AsArray().Single()!;
        await Assert.That(identity["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(identity["isLinked"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    public async Task Roles_CanBeListedFetchedUpdatedAndDeleted()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();
        var role = await CreateRoleAsync(root, "user:read");
        var id = role["id"]!.GetValue<Guid>();
        var holder = await CreateUserAsync(root, Names.UniqueLogin(), roleId: id);

        using var list = await root.GetAsync($"{Api}/roles");
        await list.AssertStatusAsync(HttpStatusCode.OK);
        await Assert.That((await ReadAsync(list))["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()))
            .Contains(id);

        using var single = await root.GetAsync($"{Api}/roles/{id}");
        await single.AssertStatusAsync(HttpStatusCode.OK);
        await Assert.That((await ReadAsync(single))["usersCount"]!.GetValue<int>()).IsEqualTo(1);

        var newName = Names.UniqueRoleName();
        using var update = await root.PutAsJsonAsync($"{Api}/roles/{id}", new { name = newName, accesses = new[] { "role:read" } });
        await update.AssertStatusAsync(HttpStatusCode.OK);
        var updated = await ReadAsync(update);
        await Assert.That(updated["name"]!.GetValue<string>()).IsEqualTo(newName);
        await Assert.That(updated["accesses"]!.AsArray().Select(a => a!.GetValue<string>())).IsEquivalentTo(["role:read"]);

        using var blocked = await root.DeleteAsync($"{Api}/roles/{id}");
        await blocked.AssertStatusAsync(HttpStatusCode.Conflict);

        using var forced = await root.DeleteAsync($"{Api}/roles/{id}?force=true");
        await forced.AssertStatusAsync(HttpStatusCode.NoContent);

        using var gone = await root.GetAsync($"{Api}/roles/{id}");
        await gone.AssertStatusAsync(HttpStatusCode.NotFound);

        using var holderResponse = await root.GetAsync($"{Api}/users/{holder["id"]!.GetValue<Guid>()}");
        await Assert.That((await ReadAsync(holderResponse))["roleId"]).IsNull();
    }

    [Test]
    public async Task Resources_ListEveryResourceWithItsPermissions()
    {
        await using var host = await StartHostAsync();
        using var root = await host.CreateRootClientAsync();

        using var response = await root.GetAsync($"{Api}/resources");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var resources = (await ReadAsync(response)).AsArray()
            .ToDictionary(
                r => r!["name"]!.GetValue<string>(),
                r => r!["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ToArray());

        await Assert.That(resources["user"]).IsEquivalentTo(["create", "delete", "edit", "grant", "read"]);
        await Assert.That(resources["role"]).IsEquivalentTo(["create", "delete", "edit", "read"]);
        await Assert.That(resources["identity"]).IsEquivalentTo(["read"]);
    }
}
