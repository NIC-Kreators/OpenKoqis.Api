using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Application.Security;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class HumansCallerResolverTests : HumansIntegrationTest
{
    private static async Task SaveAsync(HumansTestHost host, Role[] roles, User[] users)
    {
        await using var scope = host.NewScope();
        var roleRepository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        foreach (var role in roles)
            roleRepository.Add(role);

        foreach (var user in users)
            userRepository.Add(user);

        var saved = await unitOfWork.SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task<Caller?> ResolveAsync(HumansTestHost host, string identityId)
    {
        await using var scope = host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<ICallerResolver>().Resolve(identityId);
    }

    /// <summary>
    /// An identity no user is linked to resolves to no caller.
    /// </summary>
    [Test]
    public async Task Resolve_UnknownIdentity_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        var caller = await ResolveAsync(host, $"identity-{Guid.NewGuid()}");

        // Assert
        caller.Should().BeNull();
    }

    /// <summary>
    /// The identity of a soft-deleted user resolves to no caller.
    /// </summary>
    [Test]
    public async Task Resolve_SoftDeletedUser_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await SaveAsync(host, [], [user]);

        // Act
        var caller = await ResolveAsync(host, user.IdentityId);

        // Assert
        caller.Should().BeNull();
    }

    /// <summary>
    /// The root resolves as root with an empty access set.
    /// </summary>
    [Test]
    public async Task Resolve_Root_ReturnsRootWithEmptyAccess()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var root = NewRoot();
        await SaveAsync(host, [], [root]);

        // Act
        var caller = await ResolveAsync(host, root.IdentityId);

        // Assert
        caller.Should().NotBeNull();
        caller!.UserId.Should().Be(root.Id);
        caller.IsRoot.Should().BeTrue();
        caller.Access.Should().BeEmpty();
    }

    /// <summary>
    /// A user with a role and dedicated access resolves to the role's accesses merged with the dedicated ones.
    /// </summary>
    [Test]
    public async Task Resolve_UserWithRoleAndDedicatedAccess_ReturnsMergedAccess()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole(accesses: ["bins:write", "users:read"]);
        var user = NewUser(roleId: role.Id, dedicatedAccess: "bins:read");
        await SaveAsync(host, [role], [user]);

        // Act
        var caller = await ResolveAsync(host, user.IdentityId);

        // Assert
        caller.Should().NotBeNull();
        caller!.UserId.Should().Be(user.Id);
        caller.IsRoot.Should().BeFalse();
        caller.Access.Should().BeEquivalentTo(AccessesOf("bins:read,write", "users:read"));
    }

    /// <summary>
    /// A user without a role resolves to their dedicated access only.
    /// </summary>
    [Test]
    public async Task Resolve_UserWithoutRole_ReturnsDedicatedAccessOnly()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(dedicatedAccess: "bins:read");
        await SaveAsync(host, [], [user]);

        // Act
        var caller = await ResolveAsync(host, user.IdentityId);

        // Assert
        caller.Should().NotBeNull();
        caller!.IsRoot.Should().BeFalse();
        caller.Access.Should().BeEquivalentTo(AccessesOf("bins:read"));
    }
}
