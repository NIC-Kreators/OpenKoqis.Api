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

public class CreateRoleCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();

    private CreateRoleCommandHandler CreateHandler() => new(_unitOfWork, _roleRepository);

    private void SetupSaveSucceeds()
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

    private void SetupSaveFails(Error error)
        => _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(error);

    private void AssertNoPortCalled()
    {
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
    }

    private static CreateRoleCommandRequest RequestFor(
        string name = "Operators",
        Caller? actor = null,
        params string[] accesses)
        => new()
        {
            Name = name,
            Accesses = accesses.Length > 0 ? accesses : ["bins:read"],
            Actor = actor ?? CallerWith(),
        };

    [Test]
    public async Task Handle_ValidRequest_AddsSavesAndReturnsRole()
    {
        Role? added = null;
        _roleRepository.Add(Arg.Do<Role>(r => added = r));
        SetupSaveSucceeds();
        var actor = CallerWith();
        var creator = actor.UserId;
        var request = RequestFor("  Operators  ", actor, "bins:read", "bins:write", "users:read");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeFalse();
        added.Should().NotBeNull();
        added!.Name.Should().Be("Operators");
        added.Accesses.Should().BeEquivalentTo(AccessesOf("bins:read,write", "users:read"));
        added.CreatedBy.Should().Be(creator);
        _roleRepository.Received(1).Add(Arg.Any<Role>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        result.Value.Role.Id.Should().Be(added.Id);
        result.Value.Role.Name.Should().Be("Operators");
        result.Value.Role.CreatedBy.Should().Be(creator);
        result.Value.Role.Accesses.Should().BeEquivalentTo(added.Accesses.Select(a => a.ToString()));
    }

    [Test]
    public async Task Handle_InvalidAccessString_ReturnsAccessErrorAndCallsNoPort()
    {
        var result = await CreateHandler().Handle(RequestFor(accesses: "not-an-access"), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Access.InvalidAccessString");
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_EmptyAccessList_ReturnsAtLeastOneAccessErrorAndCallsNoPort()
    {
        var request = new CreateRoleCommandRequest { Name = "Operators", Accesses = [], Actor = CallerWith() };

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Role.AtLeastOneAccessShouldBeDefined");
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_InvalidName_ReturnsInvalidNameAndCallsNoPort()
    {
        var result = await CreateHandler().Handle(RequestFor("Op3rators"), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Role.InvalidName");
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_SaveReturnsError_ReturnsError()
    {
        SetupSaveFails(RoleErrors.NameAlreadyExists("Operators"));

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Role.NameAlreadyExists");
    }

    [Test]
    public async Task Handle_AccessNotCoveredByActor_ReturnsAccessNotCoveredAndCallsNoPort()
    {
        var request = RequestFor(actor: CallerWith("bins:read"), accesses: "bins:write");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        result.Errors.Single().Code.Should().Be("Caller.AccessNotCovered");
        result.Errors.Single().Type.Should().Be(ErrorType.Forbidden);
        AssertNoPortCalled();
    }

    [Test]
    public async Task Handle_AccessCoveredByActorWildcard_Succeeds()
    {
        SetupSaveSucceeds();
        var request = RequestFor(actor: CallerWith("bins:*"), accesses: "bins:read");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeFalse();
    }

    [Test]
    public async Task Handle_RootActorWithoutAccess_Succeeds()
    {
        SetupSaveSucceeds();
        var request = RequestFor(actor: RootCaller(), accesses: "users:write");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeFalse();
    }
}
