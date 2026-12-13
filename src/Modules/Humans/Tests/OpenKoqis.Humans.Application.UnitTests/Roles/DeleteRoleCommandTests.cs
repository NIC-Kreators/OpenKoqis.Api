using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Roles;

public class DeleteRoleCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();

    private DeleteRoleCommandHandler CreateHandler() => new(_unitOfWork, _roleRepository, _userRepository);

    private void SetupRole(Role? role)
        => _roleRepository.GetRoleWithId(Arg.Any<RoleId>(), Arg.Any<CancellationToken>()).Returns(role);

    private void SetupAssignedUsers(params User[] users)
        => _userRepository.GetActiveUsersWithRole(Arg.Any<RoleId>(), Arg.Any<CancellationToken>()).Returns(users);

    private void SetupSaveSucceeds()
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

    private void SetupHappyPath(Role role, params User[] users)
    {
        SetupRole(role);
        SetupAssignedUsers(users);
        SetupSaveSucceeds();
    }

    private static User UserWithRole(Role role, string login, string dedicatedAccess)
        => RegularUser(login, $"identity-{login}", role.Id, dedicatedAccess);

    private static DeleteRoleCommandRequest RequestFor(Role role, bool force = false)
        => new() { Id = role.Id, Force = force };

    [Test]
    public async Task Handle_RoleNotFound_ReturnsNotFoundAndTouchesNothingElse()
    {
        SetupRole(null);

        var result = await CreateHandler().Handle(new DeleteRoleCommandRequest { Id = RoleId.New() }, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().BeEquivalentTo(["Role.NotFound"]);
        await _userRepository.DidNotReceive().GetActiveUsersWithRole(Arg.Any<RoleId>(), Arg.Any<CancellationToken>());
        _roleRepository.DidNotReceive().Remove(Arg.Any<Role>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_NoAssignedUsers_RemovesRoleAndSaves()
    {
        var role = RoleWith("bins:read");
        SetupHappyPath(role);

        var result = await CreateHandler().Handle(RequestFor(role), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().Be(Result.Deleted);
        _roleRepository.Received(1).Remove(role);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_AssignedUsersWithoutForce_ReturnsHasAssignedUsersAndChangesNothing()
    {
        var role = RoleWith("bins:read");
        var first = UserWithRole(role, "first", "reports:read");
        var second = UserWithRole(role, "second", "users:write");
        SetupHappyPath(role, first, second);

        var result = await CreateHandler().Handle(RequestFor(role), CancellationToken.None);

        result.IsError.Should().BeTrue();
        var error = result.FirstError;
        error.Code.Should().Be("Role.HasAssignedUsers");
        error.Type.Should().Be(ErrorType.Conflict);
        error.Metadata![RoleFeatureErrors.UsersCountMetadataKey].Should().Be(2);
        error.Metadata[RoleFeatureErrors.RoleIdMetadataKey].Should().Be(role.Id.ToString());
        first.RoleId.Should().Be(role.Id);
        second.RoleId.Should().Be(role.Id);
        _roleRepository.DidNotReceive().Remove(Arg.Any<Role>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_AssignedUsersWithForce_UnassignsUsersKeepsDedicatedAccessAndDeletes()
    {
        var role = RoleWith("bins:read");
        var first = UserWithRole(role, "first", "reports:read");
        var second = UserWithRole(role, "second", "users:write");
        SetupHappyPath(role, first, second);

        var result = await CreateHandler().Handle(RequestFor(role, force: true), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().Be(Result.Deleted);
        first.RoleId.Should().BeNull();
        second.RoleId.Should().BeNull();
        first.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("reports:read"));
        second.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("users:write"));
        _roleRepository.Received(1).Remove(role);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_SaveFails_ReturnsSaveErrors()
    {
        var role = RoleWith("bins:read");
        SetupRole(role);
        SetupAssignedUsers();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Error.Failure("Db.Failed"));

        var result = await CreateHandler().Handle(RequestFor(role), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Db.Failed");
    }
}
