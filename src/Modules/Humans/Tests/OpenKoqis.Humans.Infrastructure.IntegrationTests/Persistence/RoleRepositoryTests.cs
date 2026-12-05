using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class RoleRepositoryTests : HumansIntegrationTest
{
    private static async Task SaveRoleAsync(HumansTestHost host, params Role[] roles)
    {
        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        foreach (var role in roles)
            repository.Add(role);

        var saved = await unitOfWork.SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task SaveUserAsync(HumansTestHost host, params User[] users)
    {
        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        foreach (var user in users)
            repository.Add(user);

        var saved = await unitOfWork.SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task<Role?> LoadAsync(HumansTestHost host, RoleId id)
    {
        await using var scope = host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<IRoleRepository>().GetRoleWithId(id);
    }

    private static async Task<User?> LoadUserAsync(HumansTestHost host, UserId id)
    {
        await using var scope = host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetUserWithIdIncludingDeleted(id);
    }

    /// <summary>
    /// Id, name, merged accesses, creator and timestamps of a role survive a round-trip.
    /// </summary>
    [Test]
    public async Task GetRoleWithId_SavedRole_RoundTripsEveryField()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var createdBy = UserId.New();
        var role = NewRole(UniqueRoleName(), createdBy, "bin:read", "bin:write", "user:read");
        await SaveRoleAsync(host, role);

        // Act
        var loaded = await LoadAsync(host, role.Id);

        // Assert
        loaded.Should().NotBeNull();
        loaded!.Id.Should().Be(role.Id);
        loaded.Name.Should().Be(role.Name);
        loaded.Accesses.SetEquals(AccessesOf("bin:read,write", "user:read")).Should().BeTrue();
        loaded.CreatedBy.Should().Be(createdBy);
        loaded.CreatedAt.Should().BeCloseTo(role.CreatedAt, TimeSpan.FromMilliseconds(1));
        loaded.UpdatedAt.Should().BeCloseTo(role.UpdatedAt, TimeSpan.FromMilliseconds(1));
    }

    /// <summary>
    /// GetRoleWithId returns null for an id no role has.
    /// </summary>
    [Test]
    public async Task GetRoleWithId_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        var loaded = await LoadAsync(host, RoleId.New());

        // Assert
        loaded.Should().BeNull();
    }

    /// <summary>
    /// A role loaded through the repository is tracked: renaming it, granting and revoking accesses, then saving
    /// persists the changes.
    /// </summary>
    [Test]
    public async Task SaveChanges_LoadedRoleModified_PersistsChanges()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole(accesses: ["bin:read", "user:read"]);
        await SaveRoleAsync(host, role);
        var newName = UniqueRoleName();

        // Act
        await using (var scope = host.NewScope())
        {
            var tracked = await scope.ServiceProvider.GetRequiredService<IRoleRepository>().GetRoleWithId(role.Id);
            tracked.Should().NotBeNull();
            tracked!.Rename(newName).IsError.Should().BeFalse();
            tracked.GrantAccess(AccessesOf("device:*")).IsError.Should().BeFalse();
            tracked.RevokeAccess(AccessesOf("user:read")).IsError.Should().BeFalse();

            var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
            saved.IsError.Should().BeFalse();
        }

        // Assert
        var loaded = await LoadAsync(host, role.Id);
        loaded.Should().NotBeNull();
        loaded!.Name.Should().Be(newName);
        loaded.Accesses.SetEquals(AccessesOf("bin:read", "device:*")).Should().BeTrue();
        loaded.UpdatedAt.Should().BeAfter(role.UpdatedAt);
    }

    /// <summary>
    /// Removing a role through the repository and saving deletes it.
    /// </summary>
    [Test]
    public async Task Remove_ExistingRole_DeletesRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        await SaveRoleAsync(host, role);

        // Act
        await using (var scope = host.NewScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
            var tracked = await repository.GetRoleWithId(role.Id);
            tracked.Should().NotBeNull();
            repository.Remove(tracked!);

            var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
            saved.IsError.Should().BeFalse();
        }

        // Assert
        var loaded = await LoadAsync(host, role.Id);
        loaded.Should().BeNull();
    }

    /// <summary>
    /// Removing a role unassigns its users, soft-deleted ones included, without touching the users themselves.
    /// </summary>
    [Test]
    public async Task Remove_RoleWithUsers_UnassignsActiveAndSoftDeletedUsers()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        await SaveRoleAsync(host, role);
        var active = NewUser(roleId: role.Id);
        var deleted = NewUser(roleId: role.Id);
        deleted.Delete().IsError.Should().BeFalse();
        await SaveUserAsync(host, active, deleted);

        // Act
        await using (var scope = host.NewScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
            var tracked = await repository.GetRoleWithId(role.Id);
            tracked.Should().NotBeNull();
            repository.Remove(tracked!);

            var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
            saved.IsError.Should().BeFalse();
        }

        // Assert
        var loadedActive = await LoadUserAsync(host, active.Id);
        var loadedDeleted = await LoadUserAsync(host, deleted.Id);
        loadedActive.Should().NotBeNull();
        loadedActive!.RoleId.Should().BeNull();
        loadedDeleted.Should().NotBeNull();
        loadedDeleted!.RoleId.Should().BeNull();
        loadedDeleted.DeletedAt.Should().NotBeNull();
    }
}
