using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class UpdateUserAccessCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IAccessProjection _accessProjection = Substitute.For<IAccessProjection>();

    private UpdateUserAccessCommandHandler CreateHandler() => new(
        _unitOfWork,
        _userRepository,
        _roleRepository,
        _accessProjection,
        NullLogger<UpdateUserAccessCommandHandler>.Instance);

    private void SetupUser(User? user)
        => _userRepository.GetUserWithId(Arg.Any<UserId>(), Arg.Any<CancellationToken>()).Returns(user);

    private void SetupRole(Role? role)
        => _roleRepository.GetRoleWithId(Arg.Any<RoleId>(), Arg.Any<CancellationToken>()).Returns(role);

    private void SetupSaveSucceeds()
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

    private void SetupProjectionSucceeds()
        => _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());

    private void AssertNoPortCalled()
    {
        _userRepository.ReceivedCalls().Should().BeEmpty();
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
        _accessProjection.ReceivedCalls().Should().BeEmpty();
    }

    private static UpdateUserAccessCommandRequest RequestFor(
        UserId id,
        RoleId? roleId = null,
        params string[] dedicatedAccess)
        => new()
        {
            Id = id,
            RoleId = roleId,
            DedicatedAccess = dedicatedAccess.Length > 0 ? dedicatedAccess : ["users:write"],
            Actor = CallerWith(),
        };

    /// <summary>
    /// A valid request with a role replaces the user's role and dedicated access, saves, projects the user with that
    /// role and returns the new access in the response.
    /// </summary>
    [Test]
    public async Task Handle_ValidRequestWithRole_UpdatesUserSavesAndProjectsWithRole()
    {
        // Arrange
        var user = RegularUser(roleId: RoleId.New(), dedicatedAccess: "bins:read");
        var role = RoleWith("bins:read");
        SetupUser(user);
        SetupRole(role);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestFor(user.Id, role.Id, "users:write", "reports:read");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        user.RoleId.Should().Be(role.Id);
        user.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("users:write", "reports:read"));
        result.Value.User.RoleId.Should().Be(role.Id);
        result.Value.User.DedicatedAccess.Should().BeEquivalentTo(UserDto.FromUser(user, role).DedicatedAccess);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.Received(1).UserAccessChanged(user, role, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A request without a role clears the user's existing role and projects the user with a null role.
    /// </summary>
    [Test]
    public async Task Handle_RequestWithoutRole_ClearsRoleAndProjectsWithNull()
    {
        // Arrange
        var user = RegularUser(roleId: RoleId.New(), dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestFor(user.Id, null, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        user.RoleId.Should().BeNull();
        user.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("users:write"));
        result.Value.User.RoleId.Should().BeNull();
        await _accessProjection.Received(1).UserAccessChanged(user, null, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// An access string that cannot be parsed fails with its access error, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_InvalidAccessString_ReturnsAccessErrorAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(UserId.New(), null, "not-an-access");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    /// <summary>
    /// An empty dedicated access list fails with <c>User.AtLeastOneAccessShouldBeDefined</c>, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_EmptyAccessList_ReturnsAtLeastOneAccessErrorAndCallsNoPort()
    {
        // Arrange
        var request = new UpdateUserAccessCommandRequest { Id = UserId.New(), DedicatedAccess = [], Actor = CallerWith() };

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("User.AtLeastOneAccessShouldBeDefined");
        AssertNoPortCalled();
    }

    /// <summary>
    /// An empty role id fails with <c>User.EmptyRoleId</c>, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_EmptyRoleId_ReturnsEmptyRoleIdErrorAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(UserId.New(), default(RoleId), "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("User.EmptyRoleId");
        AssertNoPortCalled();
    }

    /// <summary>
    /// Every invalid input is reported together, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_SeveralInvalidInputs_ReturnsAllErrorsAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(UserId.New(), default(RoleId), "not-an-access");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain(["Access.InvalidAccessString", "User.EmptyRoleId"]);
        AssertNoPortCalled();
    }

    /// <summary>
    /// Every invalid access string is reported, not just the first, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_SeveralInvalidAccessStrings_ReturnsAllErrorsAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(UserId.New(), null, "not-an-access", "also-not-an-access");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Access.InvalidAccessString", "Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    /// <summary>
    /// A missing user fails with <c>User.NotFound</c>; nothing is saved or projected.
    /// </summary>
    [Test]
    public async Task Handle_UserNotFound_ReturnsNotFoundAndDoesNotSaveOrProject()
    {
        // Arrange
        SetupUser(null);
        SetupRole(RoleWith());
        var request = RequestFor(UserId.New(), RoleId.New(), "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("User.NotFound");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.DidNotReceiveWithAnyArgs().UserAccessChanged(null!, null);
    }

    /// <summary>
    /// A given role id that matches no role fails with <c>Role.NotFound</c>; nothing is saved or projected and the
    /// user is unchanged.
    /// </summary>
    [Test]
    public async Task Handle_RoleNotFound_ReturnsRoleNotFoundAndDoesNotSaveOrProject()
    {
        // Arrange
        var originalRoleId = RoleId.New();
        var user = RegularUser(roleId: originalRoleId, dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupRole(null);
        var request = RequestFor(user.Id, RoleId.New(), "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Role.NotFound");
        user.RoleId.Should().Be(originalRoleId);
        user.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("bins:read"));
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.DidNotReceiveWithAnyArgs().UserAccessChanged(null!, null);
    }

    /// <summary>
    /// The root user's access cannot be changed: <c>User.RootAccessIsImmutable</c> is returned and nothing is saved
    /// or projected.
    /// </summary>
    [Test]
    public async Task Handle_RootUser_ReturnsRootAccessIsImmutableAndDoesNotSaveOrProject()
    {
        // Arrange
        var root = RootUser();
        var role = RoleWith("bins:read");
        SetupUser(root);
        SetupRole(role);
        var request = RequestFor(root.Id, role.Id, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("User.RootAccessIsImmutable");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.DidNotReceiveWithAnyArgs().UserAccessChanged(null!, null);
    }

    /// <summary>
    /// When saving fails, its errors are returned and the access is not projected.
    /// </summary>
    [Test]
    public async Task Handle_SaveReturnsError_ReturnsErrorAndDoesNotProject()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        SetupUser(user);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Error.Failure("Db.Failed"));
        var request = RequestFor(user.Id, null, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Db.Failed");
        await _accessProjection.DidNotReceiveWithAnyArgs().UserAccessChanged(null!, null);
    }

    /// <summary>
    /// When the projection returns errors, the result is a single <c>User.AccessProjectionFailed</c> failure carrying
    /// the user id in its metadata.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionReturnsError_ReturnsAccessProjectionFailedWithUserId()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupSaveSucceeds();
        _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .Returns(Error.Failure("Idp.Failed"));
        var request = RequestFor(user.Id, null, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        var error = result.Errors.Single();
        error.Code.Should().Be("User.AccessProjectionFailed");
        error.Type.Should().Be(ErrorType.Failure);
        error.Metadata.Should().ContainKey(UserFeatureErrors.UserIdMetadataKey);
        error.Metadata![UserFeatureErrors.UserIdMetadataKey].Should().Be(user.Id.ToString());
    }

    /// <summary>
    /// When the projection throws, no exception escapes and the result is a single <c>User.AccessProjectionFailed</c>
    /// failure carrying the user id in its metadata.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionThrows_ReturnsAccessProjectionFailedWithUserId()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupSaveSucceeds();
        _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());
        var request = RequestFor(user.Id, null, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        var error = result.Errors.Single();
        error.Code.Should().Be("User.AccessProjectionFailed");
        error.Type.Should().Be(ErrorType.Failure);
        error.Metadata.Should().ContainKey(UserFeatureErrors.UserIdMetadataKey);
        error.Metadata![UserFeatureErrors.UserIdMetadataKey].Should().Be(user.Id.ToString());
    }

    /// <summary>
    /// The response carries the name of the role that was assigned.
    /// </summary>
    [Test]
    public async Task Handle_RequestWithRole_ReturnsAssignedRoleName()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        var role = RoleWith("bins:read");
        SetupUser(user);
        SetupRole(role);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestFor(user.Id, role.Id, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.User.RoleName.Should().Be(role.Name);
    }

    /// <summary>
    /// Clearing the role leaves the response without a role name.
    /// </summary>
    [Test]
    public async Task Handle_RoleCleared_ReturnsNullRoleName()
    {
        // Arrange
        var user = RegularUser(roleId: RoleId.New(), dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestFor(user.Id, null, "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.User.RoleName.Should().BeNull();
    }

    private static UpdateUserAccessCommandRequest RequestWithActor(
        UserId id, Caller actor, string[] dedicatedAccess, RoleId? roleId = null)
        => new() { Id = id, RoleId = roleId, DedicatedAccess = dedicatedAccess, Actor = actor };

    /// <summary>
    /// A dedicated access the actor's own access does not cover fails with a single <c>Caller.AccessNotCovered</c>
    /// forbidden error, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_DedicatedAccessNotCoveredByActor_ReturnsAccessNotCoveredAndCallsNoPort()
    {
        // Arrange
        var request = RequestWithActor(UserId.New(), CallerWith("bins:read"), ["bins:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        result.Errors.Single().Code.Should().Be("Caller.AccessNotCovered");
        result.Errors.Single().Type.Should().Be(ErrorType.Forbidden);
        AssertNoPortCalled();
    }

    /// <summary>
    /// Every dedicated access the actor does not cover is reported as its own error, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_SeveralDedicatedAccessesNotCoveredByActor_ReturnsOneErrorEachAndCallsNoPort()
    {
        // Arrange
        var request = RequestWithActor(
            UserId.New(), CallerWith("bins:read"), ["bins:write", "users:read", "bins:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Caller.AccessNotCovered", "Caller.AccessNotCovered");
        AssertNoPortCalled();
    }

    /// <summary>
    /// A role with an access the actor's own access does not cover fails with <c>Caller.AccessNotCovered</c>; the
    /// user is not changed, saved or projected.
    /// </summary>
    [Test]
    public async Task Handle_RoleAccessNotCoveredByActor_ReturnsAccessNotCoveredAndChangesNothing()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        var role = RoleWith("users:write");
        SetupUser(user);
        SetupRole(role);
        var request = RequestWithActor(user.Id, CallerWith("bins:read"), ["bins:read"], role.Id);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Caller.AccessNotCovered");
        user.RoleId.Should().BeNull();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
        _accessProjection.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// A dedicated access covered through a wildcard of the actor's own access is accepted.
    /// </summary>
    [Test]
    public async Task Handle_DedicatedAccessCoveredByActorWildcard_Succeeds()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "users:write");
        SetupUser(user);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestWithActor(user.Id, CallerWith("bins:*"), ["bins:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        user.DedicatedAccess.Should().BeEquivalentTo(AccessesOf("bins:read"));
    }

    /// <summary>
    /// The root actor needs no access of their own to hand out any access.
    /// </summary>
    [Test]
    public async Task Handle_RootActorWithoutAccess_Succeeds()
    {
        // Arrange
        var user = RegularUser(dedicatedAccess: "bins:read");
        SetupUser(user);
        SetupSaveSucceeds();
        SetupProjectionSucceeds();
        var request = RequestWithActor(user.Id, RootCaller(), ["users:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Input errors are returned alone when an access is also not covered by the actor, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_InvalidInputAndAccessNotCovered_ReturnsOnlyInputErrors()
    {
        // Arrange
        var request = RequestWithActor(UserId.New(), CallerWith("bins:read"), ["bogus", "bins:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    /// <summary>
    /// An actor cannot change their own access: <c>User.CannotChangeOwnAccess</c> forbidden error is returned and no
    /// port is called.
    /// </summary>
    [Test]
    public async Task Handle_ActorTargetsSelf_ReturnsCannotChangeOwnAccessAndCallsNoPort()
    {
        // Arrange
        var actor = CallerWith("bins:read");
        var request = RequestWithActor(actor.UserId, actor, ["bins:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        result.Errors.Single().Code.Should().Be("User.CannotChangeOwnAccess");
        result.Errors.Single().Type.Should().Be(ErrorType.Forbidden);
        AssertNoPortCalled();
    }
}
