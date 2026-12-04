using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Keycloak;

public class KeycloakAccessProjectionTests : HumansIntegrationTest
{
    private static async Task<Identity> CreateIdentityAsync(IIdentityProvider identityProvider, Login login)
    {
        var created = await identityProvider.Create(login, Password);
        created.IsError.Should().BeFalse();

        return created.Value;
    }

    private static async Task<IReadOnlySet<string>> TokenAccessesAsync(IIdentityProvider identityProvider, Login login)
    {
        var tokens = await identityProvider.RequestTokens(login, Password);
        tokens.IsError.Should().BeFalse();

        return AccessTokenClaims.Accesses(tokens.Value.AccessToken);
    }

    /// <summary>
    /// A user's token carries the union of its role's accesses and its dedicated accesses.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_RoleAndDedicatedAccess_TokenCarriesUnion()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read,write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read", "bin:read"]);

        // Act
        var roleResult = await projection.RoleChanged(role);
        var userResult = await projection.UserAccessChanged(user, role);

        // Assert
        roleResult.IsError.Should().BeFalse();
        userResult.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read", "bin:write", "user:read"]);
    }

    /// <summary>
    /// Projecting a user also projects its role when the role was never projected before.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_RoleNeverProjected_RoleAccessesReachToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read,write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);

        // Act
        var result = await projection.UserAccessChanged(user, role);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read", "bin:write", "user:read"]);
    }

    /// <summary>
    /// Repeating the projection with the same state leaves the token's accesses and the user's client roles unchanged.
    /// </summary>
    [Test]
    public async Task Projection_RepeatedWithSameState_IsIdempotent()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read,write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read", "bin:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(user, role)).IsError.Should().BeFalse();
        var accessesBefore = await TokenAccessesAsync(identityProvider, login);
        var directRolesBefore = await Fixture.KeycloakAdmin.GetDirectClientRolesAsync(identity.Id, KeycloakAdmin.ClientId);

        // Act
        var roleResult = await projection.RoleChanged(role);
        var userResult = await projection.UserAccessChanged(user, role);

        // Assert
        roleResult.IsError.Should().BeFalse();
        userResult.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(accessesBefore);
        (await Fixture.KeycloakAdmin.GetDirectClientRolesAsync(identity.Id, KeycloakAdmin.ClientId))
            .Should().BeEquivalentTo(directRolesBefore);
    }

    /// <summary>
    /// Narrowing the dedicated access removes the dropped entries from the user's next token.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_DedicatedAccessNarrowed_DroppedEntriesLeaveToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var user = NewUser(login: login, identityId: identity.Id, dedicatedAccess: ["user:read", "bin:read"]);
        (await projection.UserAccessChanged(user, null)).IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["user:read", "bin:read"]);
        user.UpdateDedicatedAccess(AccessesOf("bin:read"), null).IsError.Should().BeFalse();

        // Act
        var result = await projection.UserAccessChanged(user, null);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read"]);
    }

    /// <summary>
    /// Granting an access to a projected role reaches the user's next token without projecting the user again.
    /// </summary>
    [Test]
    public async Task RoleChanged_AccessGranted_ReachesAssignedUserToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(user, role)).IsError.Should().BeFalse();
        role.GrantAccess(AccessesOf("order:read")).IsError.Should().BeFalse();

        // Act
        var result = await projection.RoleChanged(role);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read", "order:read", "user:read"]);
    }

    /// <summary>
    /// Revoking an access from a projected role removes it from the user's next token without projecting the user again.
    /// </summary>
    [Test]
    public async Task RoleChanged_AccessRevoked_LeavesAssignedUserToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read,write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(user, role)).IsError.Should().BeFalse();
        role.RevokeAccess(AccessesOf("bin:write")).IsError.Should().BeFalse();

        // Act
        var result = await projection.RoleChanged(role);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read", "user:read"]);
    }

    /// <summary>
    /// A role change affects every user assigned to the role.
    /// </summary>
    [Test]
    public async Task RoleChanged_TwoAssignedUsers_BothSeeGrantedAccess()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var role = NewRole(accesses: "bin:read");
        var firstLogin = LoginOf(UniqueUsername());
        var secondLogin = LoginOf(UniqueUsername());
        var firstIdentity = await CreateIdentityAsync(identityProvider, firstLogin);
        var secondIdentity = await CreateIdentityAsync(identityProvider, secondLogin);
        var firstUser = NewUser(login: firstLogin, identityId: firstIdentity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        var secondUser = NewUser(login: secondLogin, identityId: secondIdentity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(firstUser, role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(secondUser, role)).IsError.Should().BeFalse();
        role.GrantAccess(AccessesOf("order:read")).IsError.Should().BeFalse();

        // Act
        var result = await projection.RoleChanged(role);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, firstLogin)).Should().BeEquivalentTo(["bin:read", "order:read", "user:read"]);
        (await TokenAccessesAsync(identityProvider, secondLogin)).Should().BeEquivalentTo(["bin:read", "order:read", "user:read"]);
    }

    /// <summary>
    /// Deleting a projected role takes its accesses from users still assigned to it and keeps their dedicated ones.
    /// </summary>
    [Test]
    public async Task RoleDeleted_ProjectedRole_UserLosesRoleAccessesKeepsDedicated()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read,write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(user, role)).IsError.Should().BeFalse();

        // Act
        var result = await projection.RoleDeleted(role.Id);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["user:read"]);
    }

    /// <summary>
    /// Deleting a role that was never projected succeeds.
    /// </summary>
    [Test]
    public async Task RoleDeleted_RoleNeverProjected_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var role = NewRole();

        // Act
        var result = await projection.RoleDeleted(role.Id);

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Deleting the same role's projection twice succeeds both times.
    /// </summary>
    [Test]
    public async Task RoleDeleted_CalledTwice_BothSucceed()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var role = NewRole();
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();

        // Act
        var first = await projection.RoleDeleted(role.Id);
        var second = await projection.RoleDeleted(role.Id);

        // Assert
        first.IsError.Should().BeFalse();
        second.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Projecting a user with a role other than the one it is assigned to fails with a role mismatch and leaves its token unchanged.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_RoleDoesNotMatchAssignment_ReturnsRoleMismatchAndTokenUnchanged()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var role = NewRole(accesses: "bin:read");
        var otherRole = NewRole(accesses: "order:write");
        var user = NewUser(login: login, identityId: identity.Id, roleId: role.Id, dedicatedAccess: ["user:read"]);
        (await projection.RoleChanged(role)).IsError.Should().BeFalse();
        (await projection.UserAccessChanged(user, role)).IsError.Should().BeFalse();

        // Act
        var result = await projection.UserAccessChanged(user, otherRole);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.RoleMismatch(null, null).Code);
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["bin:read", "user:read"]);
    }

    /// <summary>
    /// The root user is never projected: the call succeeds and its token carries no accesses.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_RootUser_SucceedsAndTokenCarriesNoAccesses()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var root = NewRoot(login, identity.Id);

        // Act
        var result = await projection.UserAccessChanged(root, null);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEmpty();
    }

    /// <summary>
    /// A user without a role gets exactly its dedicated access in the token.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_UserWithoutRole_TokenCarriesDedicatedAccessOnly()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var user = NewUser(login: login, identityId: identity.Id, dedicatedAccess: ["user:read"]);

        // Act
        var result = await projection.UserAccessChanged(user, null);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().BeEquivalentTo(["user:read"]);
    }

    /// <summary>
    /// A wildcard permission reaches the token as written.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_WildcardDedicatedAccess_TokenContainsWildcard()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        var user = NewUser(login: login, identityId: identity.Id, dedicatedAccess: ["bin:*"]);

        // Act
        var result = await projection.UserAccessChanged(user, null);

        // Assert
        result.IsError.Should().BeFalse();
        (await TokenAccessesAsync(identityProvider, login)).Should().Contain("bin:*");
    }

    /// <summary>
    /// Projecting a user, narrowing included, never touches the role mappings of other clients.
    /// </summary>
    [Test]
    public async Task UserAccessChanged_UserHasOtherClientRole_OtherClientRoleStays()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var projection = scope.ServiceProvider.GetRequiredService<IAccessProjection>();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueUsername());
        var identity = await CreateIdentityAsync(identityProvider, login);
        await Fixture.KeycloakAdmin.AssignOtherClientRoleAsync(identity.Id);
        var user = NewUser(login: login, identityId: identity.Id, dedicatedAccess: ["user:read", "bin:read"]);

        // Act
        var firstResult = await projection.UserAccessChanged(user, null);
        user.UpdateDedicatedAccess(AccessesOf("bin:read"), null).IsError.Should().BeFalse();
        var secondResult = await projection.UserAccessChanged(user, null);

        // Assert
        firstResult.IsError.Should().BeFalse();
        secondResult.IsError.Should().BeFalse();
        (await Fixture.KeycloakAdmin.GetDirectClientRolesAsync(identity.Id, KeycloakAdmin.OtherClientId))
            .Should().Contain(KeycloakAdmin.OtherClientRole);

        var tokens = await identityProvider.RequestTokens(login, Password);
        tokens.IsError.Should().BeFalse();
        AccessTokenClaims.ClientRoles(tokens.Value.AccessToken, KeycloakAdmin.OtherClientId)
            .Should().Contain(KeycloakAdmin.OtherClientRole);
    }
}
