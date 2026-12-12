using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class RestoreUserCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();

    private RestoreUserCommandHandler CreateHandler() => new(
        _unitOfWork,
        _userRepository,
        _roleRepository,
        _identityProvider,
        NullLogger<RestoreUserCommandHandler>.Instance);

    private static User DeletedRegularUser(RoleId? roleId = null)
    {
        var user = RegularUser("ivan", "idp-1", roleId, "bins:read");
        user.Delete();
        return user;
    }

    [Test]
    public async Task Handle_DisabledIdentity_EnablesRestoresAndSaves()
    {
        var user = DeletedRegularUser();
        var identity = IdentityOf("ivan", user.IdentityId, isEnabled: false);
        _userRepository.GetUserWithIdIncludingDeleted(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _identityProvider.FindById(user.IdentityId, Arg.Any<CancellationToken>()).Returns(identity);
        _identityProvider.SetEnabled(identity.Id, true, Arg.Any<CancellationToken>()).Returns(Result.Success);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(new RestoreUserCommandRequest { Id = user.Id }, CancellationToken.None);

        result.IsError.Should().BeFalse();
        user.DeletedAt.Should().BeNull();
        await _identityProvider.Received(1).SetEnabled(identity.Id, true, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_SaveFailsAfterEnabling_DisablesIdentityAgain()
    {
        var user = DeletedRegularUser();
        var identity = IdentityOf("ivan", user.IdentityId, isEnabled: false);
        _userRepository.GetUserWithIdIncludingDeleted(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _identityProvider.FindById(user.IdentityId, Arg.Any<CancellationToken>()).Returns(identity);
        _identityProvider.SetEnabled(identity.Id, true, Arg.Any<CancellationToken>()).Returns(Result.Success);
        _identityProvider.SetEnabled(identity.Id, false, Arg.Any<CancellationToken>()).Returns(Result.Success);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Error.Failure("Db.Failed"));

        var result = await CreateHandler().Handle(new RestoreUserCommandRequest { Id = user.Id }, CancellationToken.None);

        result.IsError.Should().BeTrue();
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_UserNotFound_ReturnsNotFound()
    {
        var id = UserId.New();
        _userRepository.GetUserWithIdIncludingDeleted(id, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await CreateHandler().Handle(new RestoreUserCommandRequest { Id = id }, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("User.NotFound");
    }
}
