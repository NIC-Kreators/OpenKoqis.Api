using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Roles;

public class UpdateRoleCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IAccessProjection _accessProjection = Substitute.For<IAccessProjection>();

    private UpdateRoleCommandHandler CreateHandler() => new(
        _unitOfWork,
        _roleRepository,
        _accessProjection,
        NullLogger<UpdateRoleCommandHandler>.Instance);

    private void SetupSaveSucceeds()
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

    private void SetupSaveFails(Error error)
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(error);

    private void SetupProjectionSucceeds()
        => _accessProjection.RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());

    private void SetupRoleFound(Role role)
        => _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns(role);

    /// <summary>
    /// Records the accesses the role has at each <c>RoleChanged</c> call, since the role instance is mutated afterwards.
    /// </summary>
    private List<Access[]> CaptureProjectedAccesses()
    {
        List<Access[]> projected = [];
        _accessProjection.RoleChanged(Arg.Do<Role>(r => projected.Add([.. r.Accesses])), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());

        return projected;
    }

    private void AssertNoPortCalled()
    {
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
        _accessProjection.ReceivedCalls().Should().BeEmpty();
    }

    private static UpdateRoleCommandRequest RequestFor(
        Role role,
        string name = "Managers",
        Caller? actor = null,
        params string[] accesses)
        => new()
        {
            Id = role.Id,
            Name = name,
            Accesses = accesses.Length > 0 ? accesses : ["users:read"],
            Actor = actor ?? CallerWith(),
        };

    /// <summary>
    /// A valid request renames the role, replaces its accesses with the merged new ones, projects before saving, saves
    /// once and returns the role in the response.
    /// </summary>
    [Test]
    public async Task Handle_ValidRequest_RenamesReplacesProjectsSavesAndReturnsRole()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        SetupProjectionSucceeds();
        SetupSaveSucceeds();
        var request = RequestFor(role, "  Managers  ", accesses: ["users:read", "users:write", "alerts:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        role.Name.Should().Be("Managers");
        role.Accesses.Should().BeEquivalentTo(AccessesOf("users:read,write", "alerts:read"));
        Received.InOrder(() =>
        {
            _ = _accessProjection.RoleChanged(role, Arg.Any<CancellationToken>());
            _ = _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.Received(1).RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
        result.Value.Role.Id.Should().Be(role.Id);
        result.Value.Role.Name.Should().Be("Managers");
        result.Value.Role.Accesses.Should().BeEquivalentTo(role.Accesses.Select(a => a.ToString()));
    }

    /// <summary>
    /// A root actor may set any accesses.
    /// </summary>
    [Test]
    public async Task Handle_RootActor_UpdatesRole()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        SetupProjectionSucceeds();
        SetupSaveSucceeds();
        var request = RequestFor(role, actor: RootCaller(), accesses: "users:write");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        role.Accesses.Should().BeEquivalentTo(AccessesOf("users:write"));
    }

    /// <summary>
    /// An invalid name is returned as <c>Role.InvalidName</c>; nothing is projected or saved.
    /// </summary>
    [Test]
    public async Task Handle_InvalidName_ReturnsInvalidNameAndDoesNotProjectOrSave()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        var request = RequestFor(role, "Man4gers");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Role.InvalidName");
        await _accessProjection.DidNotReceive().RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Every invalid access string is reported, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_InvalidAccessStrings_ReturnsAllErrorsAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(RoleWith(), accesses: ["not-an-access", "also-not-an-access"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Access.InvalidAccessString", "Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    /// <summary>
    /// An empty access list fails with <c>Role.AtLeastOneAccessShouldBeDefined</c>, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_EmptyAccessList_ReturnsAtLeastOneAccessErrorAndCallsNoPort()
    {
        // Arrange
        var request = new UpdateRoleCommandRequest
        {
            Id = RoleWith().Id,
            Name = "Managers",
            Accesses = [],
            Actor = CallerWith(),
        };

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Role.AtLeastOneAccessShouldBeDefined");
        AssertNoPortCalled();
    }

    /// <summary>
    /// Each access the actor does not cover yields <c>Caller.AccessNotCovered</c>, and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_UncoveredAccesses_ReturnsAccessNotCoveredPerAccessAndCallsNoPort()
    {
        // Arrange
        var request = RequestFor(
            RoleWith(),
            actor: CallerWith("bins:read"),
            accesses: ["bins:read", "users:read", "alerts:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().HaveCount(2);
        result.Errors.Select(e => e.Code).Should().AllBe("Caller.AccessNotCovered");
        result.Errors.Select(e => e.Type).Should().AllBeEquivalentTo(ErrorType.Forbidden);
        AssertNoPortCalled();
    }

    /// <summary>
    /// A role that does not exist fails with <c>Role.NotFound</c>; nothing is projected or saved.
    /// </summary>
    [Test]
    public async Task Handle_RoleNotFound_ReturnsNotFoundAndDoesNotProjectOrSave()
    {
        // Arrange
        var role = RoleWith();
        _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns((Role?)null);
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(RoleFeatureErrors.NotFound(role.Id));
        _accessProjection.ReceivedCalls().Should().BeEmpty();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When the projection returns errors, the result is a single <c>Role.AccessProjectionFailed</c> failure carrying
    /// the role id in its metadata; nothing is saved and nothing is restored.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionReturnsError_ReturnsAccessProjectionFailedAndDoesNotSave()
    {
        // Arrange
        var role = RoleWith();
        SetupRoleFound(role);
        _accessProjection.RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>())
            .Returns(Error.Failure("Idp.Failed"));
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be("Role.AccessProjectionFailed");
        error.Type.Should().Be(ErrorType.Failure);
        error.Metadata![RoleFeatureErrors.RoleIdMetadataKey].Should().Be(role.Id.ToString());
        await _accessProjection.Received(1).RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When the projection throws, no exception escapes and the result is a single <c>Role.AccessProjectionFailed</c>
    /// failure; nothing is saved and nothing is restored.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionThrows_ReturnsAccessProjectionFailedAndDoesNotSave()
    {
        // Arrange
        var role = RoleWith();
        SetupRoleFound(role);
        _accessProjection.RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be("Role.AccessProjectionFailed");
        error.Metadata![RoleFeatureErrors.RoleIdMetadataKey].Should().Be(role.Id.ToString());
        await _accessProjection.Received(1).RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving fails, its errors are returned and the previous accesses are projected again.
    /// </summary>
    [Test]
    public async Task Handle_SaveReturnsError_ReturnsErrorAndRestoresPreviousProjection()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        var projected = CaptureProjectedAccesses();
        SetupSaveFails(RoleErrors.NameAlreadyExists("Managers"));
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Role.NameAlreadyExists");
        projected.Should().HaveCount(2);
        projected[0].Should().BeEquivalentTo(AccessesOf("users:read"));
        projected[1].Should().BeEquivalentTo(AccessesOf("bins:read"));
    }

    /// <summary>
    /// When saving throws, the exception is rethrown and the previous accesses are projected again.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrows_RethrowsAndRestoresPreviousProjection()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        var projected = CaptureProjectedAccesses();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        var request = RequestFor(role);

        // Act
        var act = async () => await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        projected.Should().HaveCount(2);
        projected[1].Should().BeEquivalentTo(AccessesOf("bins:read"));
    }

    /// <summary>
    /// When saving is cancelled, the cancellation is rethrown and the previous accesses are projected again.
    /// </summary>
    [Test]
    public async Task Handle_SaveCancelled_RethrowsAndRestoresPreviousProjection()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        var projected = CaptureProjectedAccesses();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());
        var request = RequestFor(role);

        // Act
        var act = async () => await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        projected.Should().HaveCount(2);
        projected[1].Should().BeEquivalentTo(AccessesOf("bins:read"));
    }

    /// <summary>
    /// When saving fails and the restoration returns an error, only the save error is returned.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAndRestorationReturnsError_ReturnsOnlySaveError()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        _accessProjection.RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr(), Error.Failure("Idp.Failed"));
        SetupSaveFails(RoleErrors.NameAlreadyExists("Managers"));
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Role.NameAlreadyExists");
        await _accessProjection.Received(2).RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving fails and the restoration throws, no exception escapes and only the save error is returned.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAndRestorationThrows_ReturnsOnlySaveError()
    {
        // Arrange
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        _accessProjection.RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>())
            .Returns(
                _ => Result.Success.ToErrorOr(),
                _ => throw new InvalidOperationException());
        SetupSaveFails(RoleErrors.NameAlreadyExists("Managers"));
        var request = RequestFor(role);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Role.NameAlreadyExists");
        await _accessProjection.Received(2).RoleChanged(Arg.Any<Role>(), Arg.Any<CancellationToken>());
    }
}
