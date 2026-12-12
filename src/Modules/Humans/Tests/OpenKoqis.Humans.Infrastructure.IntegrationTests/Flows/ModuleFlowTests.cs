using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Flows;

public class ModuleFlowTests : HumansIntegrationTest
{
    private const string RootCreationConstraint = "RootAdminCreation";

    private static readonly Caller RootActor = new(UserId.New(), IsRoot: true, new HashSet<Access>());

    private static async Task<ErrorOr<CreateRootAdminCommandResponse>> CreateRootAsync(HumansTestHost host, string login)
    {
        await using var scope = host.NewScope();
        var handler = HumansTestHost.Create<CreateRootAdminCommandHandler>(scope);

        return await handler.Handle(
            new CreateRootAdminCommandRequest { Login = login, FullName = "Root Admin" },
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

    private static async Task<CreateUserCommandResponse> CreateUserAsync(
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
                RoleId = roleId,
                DedicatedAccess = dedicatedAccess,
                Actor = RootActor,
            },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        return result.Value;
    }

    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_IdentityCreationAllowed_PersistsRootCreatesIdentityAndReturnsUsableInvite()
    {
        await using var host = await Fixture.StartHostAsync();
        var login = UniqueUsername();

        var result = await CreateRootAsync(host, login);

        result.IsError.Should().BeFalse();
        result.Value.Invite.Should().NotBeNull();

        await using var scope = host.NewScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(result.Value.User.Id);
        user.Should().NotBeNull();
        user!.IsRoot.Should().BeTrue();
        user.Login.Should().Be(login);

        var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();
        var accepted = await authFlow.AcceptInvite(result.Value.Invite!.FlowId, result.Value.Invite.Code);
        accepted.IsError.Should().BeFalse();
        accepted.Value.IdentityId.Should().Be(user.IdentityId);

        var setPw = await authFlow.SetPassword(accepted.Value.SessionCredential, Password);
        setPw.IsError.Should().BeFalse();

        var signedIn = await authFlow.SignInWithPassword(LoginOf(login), Password);
        signedIn.IsError.Should().BeFalse();
        signedIn.Value.IdentityId.Should().Be(user.IdentityId);
    }

    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_RootAlreadyExists_ReturnsRootAlreadyExists()
    {
        await using var host = await Fixture.StartHostAsync();
        (await CreateRootAsync(host, UniqueUsername())).IsError.Should().BeFalse();

        var result = await CreateRootAsync(host, UniqueUsername());

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.RootAlreadyExists.Code);
    }

    [Test]
    [NotInParallel(RootCreationConstraint)]
    public async Task CreateRootAdmin_TwoConcurrentCalls_ExactlyOneSucceedsAndOneRootPersisted()
    {
        await using var host = await Fixture.StartHostAsync();

        var results = await Task.WhenAll(
            CreateRootAsync(host, UniqueUsername()),
            CreateRootAsync(host, UniqueUsername()));

        results.Count(r => !r.IsError).Should().Be(1);

        var failed = results.Single(r => r.IsError);
        failed.FirstError.Code.Should().BeOneOf(
            RootAdminErrors.CreationInProgress.Code,
            UserErrors.RootAlreadyExists.Code);

        await using var scope = host.NewScope();
        var users = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUsers(new UserFilter());
        users.Data.Count(u => u.IsRoot).Should().Be(1);
    }

    [Test]
    public async Task CreateUser_WithRole_ResolvesRoleAndDedicatedAccessesFromPostgres()
    {
        await using var host = await Fixture.StartHostAsync();
        var role = await CreateRoleAsync(host, "bin:read,write");
        var login = UniqueUsername();

        var created = await CreateUserAsync(host, login, role.Id, "user:read");

        await using var scope = host.NewScope();
        var caller = await scope.ServiceProvider.GetRequiredService<ICallerResolver>().Resolve(created.User.IdentityId);
        caller.Should().NotBeNull();
        caller!.Allows("bin", "read").Should().BeTrue();
        caller.Allows("bin", "write").Should().BeTrue();
        caller.Allows("user", "read").Should().BeTrue();
    }

    [Test]
    public async Task DeleteRole_ForcedWithAssignedUser_UnassignsUserAndCallerLosesRoleAccesses()
    {
        await using var host = await Fixture.StartHostAsync();
        var role = await CreateRoleAsync(host, "bin:read,write");
        var login = UniqueUsername();
        var created = await CreateUserAsync(host, login, role.Id, "user:read");

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<DeleteRoleCommandHandler>(scope);
            var result = await handler.Handle(new DeleteRoleCommandRequest { Id = role.Id, Force = true }, CancellationToken.None);
            result.IsError.Should().BeFalse();
        }

        await using (var scope = host.NewScope())
        {
            var caller = await scope.ServiceProvider.GetRequiredService<ICallerResolver>().Resolve(created.User.IdentityId);
            caller.Should().NotBeNull();
            caller!.Allows("bin", "read").Should().BeFalse();
            caller.Allows("user", "read").Should().BeTrue();
        }
    }

    [Test]
    public async Task DeleteUserThenRestoreUser_TogglesKratosIdentityAndRevokesSessions()
    {
        await using var host = await Fixture.StartHostAsync();
        var login = UniqueUsername();
        var created = await CreateUserAsync(host, login, roleId: null, "user:read");

        string sessionToken;
        await using (var scope = host.NewScope())
        {
            var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();
            var accepted = await authFlow.AcceptInvite(created.Invite!.FlowId, created.Invite.Code);
            accepted.IsError.Should().BeFalse();
            (await authFlow.SetPassword(accepted.Value.SessionCredential, Password)).IsError.Should().BeFalse();

            var signedIn = await authFlow.SignInWithPassword(LoginOf(login), Password);
            signedIn.IsError.Should().BeFalse();
            sessionToken = signedIn.Value.SessionCredential;
        }

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<DeleteUserCommandHandler>(scope);
            (await handler.Handle(new DeleteUserCommandRequest { Id = created.User.Id }, CancellationToken.None)).IsError.Should().BeFalse();
        }

        var identityAfterDelete = await Fixture.KratosAdmin.GetIdentityAsync(created.User.IdentityId);
        identityAfterDelete!["state"]!.GetValue<string>().Should().Be("inactive");

        await using (var scope = host.NewScope())
        {
            var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();
            (await authFlow.ValidateSession(sessionToken)).IsError.Should().BeTrue();

            var signIn = await authFlow.SignInWithPassword(LoginOf(login), Password);
            signIn.IsError.Should().BeTrue();
            signIn.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
        }

        await using (var scope = host.NewScope())
        {
            var handler = HumansTestHost.Create<RestoreUserCommandHandler>(scope);
            (await handler.Handle(new RestoreUserCommandRequest { Id = created.User.Id }, CancellationToken.None)).IsError.Should().BeFalse();
        }

        var identityAfterRestore = await Fixture.KratosAdmin.GetIdentityAsync(created.User.IdentityId);
        identityAfterRestore!["state"]!.GetValue<string>().Should().Be("active");

        await using (var scope = host.NewScope())
        {
            var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();
            var signIn = await authFlow.SignInWithPassword(LoginOf(login), Password);
            signIn.IsError.Should().BeFalse();
        }
    }
}
