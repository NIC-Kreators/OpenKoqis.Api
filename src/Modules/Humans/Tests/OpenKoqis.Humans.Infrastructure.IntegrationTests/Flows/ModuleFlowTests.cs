using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Flows;

public class ModuleFlowTests : HumansIntegrationTest
{
    private const string RootCreationConstraint = "RootAdminCreation";

    /// <summary>
    /// The root performing the flows' administrative commands, so the escalation guard never interferes.
    /// </summary>
    private static readonly Caller RootActor = new(UserId.New(), IsRoot: true, new HashSet<Access>());

    private static async Task<ErrorOr<CreateRootAdminCommandResponse>> CreateRootAsync(HumansTestHost host, string login)
    {
        await using var scope = host.NewScope();
        var handler = HumansTestHost.Create<CreateRootAdminCommandHandler>(scope);

        return await handler.Handle(
            new CreateRootAdminCommandRequest { Login = login, FullName = "Root Admin", Password = Password },
            CancellationToken.None);
    }

    private static async Task<RoleDto> CreateRoleAsync(HumansTestHost host, params string[] accesses)
    {
        await using var scope = host.NewScope();
        var handler = HumansTestHost.Create<CreateRoleCommandHandler>(scope);

        var result = await handler.Handle(
            new CreateRoleCommandRequest { Name = UniqueRoleName(), Accesses = accesses, Actor = RootActor },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        return result.Value.Role;
    }

    private static async Task<UserDto> CreateUserAsync(
        HumansTestHost host,
        string login,
        RoleId? roleId,
        params string[] dedicatedAccess)
    {
        await using var scope = host.NewScope();
        var handler = HumansTestHost.Create<CreateUserCommandHandler>(scope);

        var result = await handler.Handle(
            new CreateUserCommandRequest
            {
                Login = login,
                FullName = "Ivan Ivanov",
                Password = Password,
                RoleId = roleId,
                DedicatedAccess = dedicatedAccess,
                Actor = RootActor,
            },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        return result.Value.User;
    }

    private static async Task<IReadOnlySet<string>> TokenAccessesAsync(HumansTestHost host, string login)
    {
        await using var scope = host.NewScope();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();

        var tokens = await identityProvider.RequestTokens(LoginOf(login), Password);
        tokens.IsError.Should().BeFalse();

        return AccessTokenClaims.Accesses(tokens.Value.AccessToken);
    }

    /// <summary>
    /// Creating the root admin with identity creation allowed persists a root user, creates its Keycloak identity
    /// and returns tokens that can be refreshed.
    /// </summary>
    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_IdentityCreationAllowed_PersistsRootCreatesIdentityAndReturnsUsableTokens()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = UniqueUsername();

        // Act
        var result = await CreateRootAsync(host, login);

        // Assert
        result.IsError.Should().BeFalse();

        await using var scope = host.NewScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(result.Value.User.Id);
        user.Should().NotBeNull();
        user!.IsRoot.Should().BeTrue();
        user.Login.Should().Be(login);

        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var identity = await identityProvider.FindByLogin(LoginOf(login));
        identity.Should().NotBeNull();
        identity!.Id.Should().Be(user.IdentityId);

        var refreshed = await identityProvider.RefreshTokens(result.Value.Tokens.RefreshToken);
        refreshed.IsError.Should().BeFalse();
    }

    /// <summary>
    /// A second root admin is rejected once one exists.
    /// </summary>
    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_RootAlreadyExists_ReturnsRootAlreadyExists()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        (await CreateRootAsync(host, UniqueUsername())).IsError.Should().BeFalse();

        // Act
        var result = await CreateRootAsync(host, UniqueUsername());

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.RootAlreadyExists.Code);
    }

    /// <summary>
    /// Two concurrent root admin creations yield exactly one root: one call succeeds and the other fails
    /// either on the held lock or on the existing root.
    /// </summary>
    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_TwoConcurrentCalls_ExactlyOneSucceedsAndOneRootPersisted()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        var results = await Task.WhenAll(
            CreateRootAsync(host, UniqueUsername()),
            CreateRootAsync(host, UniqueUsername()));

        // Assert
        results.Count(r => !r.IsError).Should().Be(1);

        var failed = results.Single(r => r.IsError);
        failed.FirstError.Code.Should().BeOneOf(
            RootAdminErrors.CreationInProgress.Code,
            UserErrors.RootAlreadyExists.Code);

        await using var scope = host.NewScope();
        var users = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUsers(new UserFilter());
        users.Data.Count(u => u.IsRoot).Should().Be(1);
    }

    /// <summary>
    /// A user created with a role is persisted with it, and its token carries the role's accesses and its dedicated ones.
    /// </summary>
    [Test]
    public async Task CreateUser_WithRole_PersistsRoleAndTokenCarriesRoleAndDedicatedAccesses()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = await CreateRoleAsync(host, "bin:read,write");
        var login = UniqueUsername();

        // Act
        var user = await CreateUserAsync(host, login, role.Id, "user:read");

        // Assert
        await using (var scope = host.NewScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(user.Id);
            stored.Should().NotBeNull();
            stored!.RoleId.Should().Be(role.Id);
        }

        (await TokenAccessesAsync(host, login)).Should().BeEquivalentTo(["bin:read", "bin:write", "user:read"]);
    }

    /// <summary>
    /// Force-deleting a role with an assigned user removes the role, unassigns the user in the database and takes
    /// the role's accesses from the user's next token while keeping the dedicated ones.
    /// </summary>
    [Test]
    public async Task DeleteRole_ForcedWithAssignedUser_UnassignsUserAndTokenLosesRoleAccesses()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = await CreateRoleAsync(host, "bin:read,write");
        var login = UniqueUsername();
        var user = await CreateUserAsync(host, login, role.Id, "user:read");

        // Act
        ErrorOr<Deleted> result;

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<DeleteRoleCommandHandler>(scope);
            result = await handler.Handle(
                new DeleteRoleCommandRequest { Id = role.Id, Force = true },
                CancellationToken.None);
        }

        // Assert
        result.IsError.Should().BeFalse();

        await using (var scope = host.NewScope())
        {
            var storedRole = await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoleById(role.Id);
            var storedUser = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(user.Id);

            storedRole.Should().BeNull();
            storedUser.Should().NotBeNull();
            storedUser!.RoleId.Should().BeNull();
        }

        (await TokenAccessesAsync(host, login)).Should().BeEquivalentTo(["user:read"]);
    }

    /// <summary>
    /// Deleting a user disables its Keycloak identity so sign-in fails; restoring the user enables it again.
    /// </summary>
    [Test]
    public async Task DeleteUserThenRestoreUser_TogglesIdentityEnabledAndSignIn()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = UniqueUsername();
        var user = await CreateUserAsync(host, login, roleId: null, "user:read");

        // Act
        ErrorOr<Deleted> deleted;

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<DeleteUserCommandHandler>(scope);
            deleted = await handler.Handle(new DeleteUserCommandRequest { Id = user.Id }, CancellationToken.None);
        }

        // Assert
        deleted.IsError.Should().BeFalse();
        (await Fixture.KeycloakAdmin.FindUserAsync(user.IdentityId))!["enabled"]!.GetValue<bool>().Should().BeFalse();

        await using (var scope = host.NewScope())
        {
            var tokens = await scope.ServiceProvider.GetRequiredService<IIdentityProvider>()
                .RequestTokens(LoginOf(login), Password);

            tokens.IsError.Should().BeTrue();
            tokens.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
        }

        // Act
        ErrorOr<RestoreUserCommandResponse> restored;

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<RestoreUserCommandHandler>(scope);
            restored = await handler.Handle(new RestoreUserCommandRequest { Id = user.Id }, CancellationToken.None);
        }

        // Assert
        restored.IsError.Should().BeFalse();
        (await Fixture.KeycloakAdmin.FindUserAsync(user.IdentityId))!["enabled"]!.GetValue<bool>().Should().BeTrue();
        (await TokenAccessesAsync(host, login)).Should().BeEquivalentTo(["user:read"]);
    }
}
