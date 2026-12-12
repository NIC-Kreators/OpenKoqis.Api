using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Shared.Application.Security;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Roles;

public class UpdateRoleCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();

    private UpdateRoleCommandHandler CreateHandler() => new(_unitOfWork, _roleRepository);

    private void SetupSaveSucceeds()
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

    private void SetupRoleFound(Role role)
        => _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns(role);

    private void AssertNoPortCalled()
    {
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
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

    [Test]
    public async Task Handle_ValidRequest_RenamesReplacesSavesAndReturnsRole()
    {
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        SetupSaveSucceeds();
        var request = RequestFor(role, "  Managers  ", accesses: ["users:read", "users:write", "alerts:read"]);

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeFalse();
        role.Name.Should().Be("Managers");
        role.Accesses.Should().BeEquivalentTo(AccessesOf("users:read,write", "alerts:read"));
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        result.Value.Role.Name.Should().Be("Managers");
    }

    [Test]
    public async Task Handle_RoleNotFound_ReturnsNotFound()
    {
        var role = RoleWith("bins:read");
        _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns((Role?)null);

        var result = await CreateHandler().Handle(RequestFor(role), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Role.NotFound");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_InvalidAccessString_ReturnsErrorAndCallsNoPort()
    {
        var role = RoleWith("bins:read");

        var result = await CreateHandler().Handle(RequestFor(role, accesses: "not-an-access"), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_AccessNotCoveredByActor_ReturnsForbiddenAndCallsNoPort()
    {
        var role = RoleWith("bins:read");
        var request = RequestFor(role, actor: CallerWith("bins:read"), accesses: "users:write");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Caller.AccessNotCovered");
        result.FirstError.Type.Should().Be(ErrorType.Forbidden);
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_SaveFails_ReturnsSaveErrors()
    {
        var role = RoleWith("bins:read");
        SetupRoleFound(role);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(RoleErrors.NameAlreadyExists("Managers"));

        var result = await CreateHandler().Handle(RequestFor(role), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Role.NameAlreadyExists");
    }
}
