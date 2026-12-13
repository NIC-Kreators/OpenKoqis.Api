using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Persistence;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class UpdateUserAccessCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();

    private UpdateUserAccessCommandHandler CreateHandler() => new(_unitOfWork, _userRepository, _roleRepository);

    [Test]
    public async Task Handle_ValidRequest_UpdatesAccessAndSaves()
    {
        var user = RegularUser("ivan", "idp-1", null, "bins:read");
        var role = RoleWith("alerts:read");
        _userRepository.GetUserWithId(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(
            new UpdateUserAccessCommandRequest
            {
                Id = user.Id,
                RoleId = role.Id,
                DedicatedAccess = ["bins:write"],
                Actor = CallerWith(),
            },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        user.RoleId.Should().Be(role.Id);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ActorUpdatesSelf_ReturnsCannotChangeOwnAccess()
    {
        var user = RegularUser("ivan", "idp-1", null, "bins:read");
        var actor = CallerWith() with { UserId = user.Id };

        var result = await CreateHandler().Handle(
            new UpdateUserAccessCommandRequest
            {
                Id = user.Id,
                DedicatedAccess = ["bins:write"],
                Actor = actor,
            },
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("User.CannotChangeOwnAccess");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_AccessNotCoveredByActor_ReturnsForbidden()
    {
        var user = RegularUser("ivan", "idp-1", null, "bins:read");

        var result = await CreateHandler().Handle(
            new UpdateUserAccessCommandRequest
            {
                Id = user.Id,
                DedicatedAccess = ["users:write"],
                Actor = CallerWith("bins:read"),
            },
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Caller.AccessNotCovered");
        result.FirstError.Type.Should().Be(ErrorType.Forbidden);
    }
}
