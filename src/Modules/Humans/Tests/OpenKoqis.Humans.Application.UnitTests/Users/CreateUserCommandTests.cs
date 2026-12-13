using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Security;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class CreateUserCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();
    private readonly IOptionsMonitor<HumansOptions> _options = Substitute.For<IOptionsMonitor<HumansOptions>>();

    private CreateUserCommandHandler CreateHandler() => new(
        _unitOfWork,
        _userRepository,
        _roleRepository,
        _identityProvider,
        _options,
        NullLogger<CreateUserCommandHandler>.Instance);

    private void SetupOptions(bool allowCreation = true)
        => _options.CurrentValue.Returns(new HumansOptions { IsIdentityCreationAllowed = allowCreation });

    private static CreateUserCommandRequest RequestFor(
        string login = "ivan",
        string fullName = "Ivan Petrov",
        Caller? actor = null,
        RoleId? roleId = null,
        params string[] dedicatedAccess)
        => new()
        {
            Login = login,
            FullName = fullName,
            RoleId = roleId,
            DedicatedAccess = dedicatedAccess.Length > 0 ? dedicatedAccess : ["bins:read"],
            Actor = actor ?? CallerWith(),
        };

    [Test]
    public async Task Handle_NewIdentity_CreatesCredentialLessIdentitySavesUserAndReturnsInvite()
    {
        SetupOptions(true);
        var identity = IdentityOf("idp-1", "ivan");
        var invite = new InviteDto("flow-1", "654321", DateTimeOffset.UtcNow.AddHours(24));
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns((Identity?)null);
        _identityProvider.Create(Arg.Any<Login>(), Arg.Any<Email?>(), Arg.Any<CancellationToken>()).Returns(identity);
        _identityProvider.CreateInvite(identity.Id, Arg.Any<CancellationToken>()).Returns(invite);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.User.IdentityId.Should().Be(identity.Id);
        result.Value.Invite.Should().Be(invite);
        _userRepository.Received(1).Add(Arg.Any<User>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ExistingEnabledIdentity_LinksWithoutInvite()
    {
        SetupOptions(false);
        var identity = IdentityOf("idp-existing", "ivan");
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(false);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.User.IdentityId.Should().Be(identity.Id);
        result.Value.Invite.Should().BeNull();
        await _identityProvider.DidNotReceiveWithAnyArgs().CreateInvite(default!, default);
    }

    [Test]
    public async Task Handle_ExistingDisabledIdentityWhenAllowed_EnablesSavesAndReturnsInvite()
    {
        SetupOptions(true);
        var identity = IdentityOf("idp-disabled", "ivan", isEnabled: false);
        var invite = new InviteDto("flow-2", "111222", DateTimeOffset.UtcNow.AddHours(24));
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.SetEnabled(identity.Id, true, Arg.Any<CancellationToken>()).Returns(Result.Success);
        _identityProvider.CreateInvite(identity.Id, Arg.Any<CancellationToken>()).Returns(invite);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Invite.Should().Be(invite);
        await _identityProvider.Received(1).SetEnabled(identity.Id, true, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_SaveFailsAfterCreatingIdentity_DeletesCreatedIdentity()
    {
        SetupOptions(true);
        var identity = IdentityOf("idp-1", "ivan");
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns((Identity?)null);
        _identityProvider.Create(Arg.Any<Login>(), Arg.Any<Email?>(), Arg.Any<CancellationToken>()).Returns(identity);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Error.Failure("Db.Failed"));
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.Delete(identity.Id, Arg.Any<CancellationToken>()).Returns(Result.Deleted);

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_AccessNotCoveredByActor_ReturnsForbiddenWithoutCallingProvider()
    {
        SetupOptions(true);
        var request = RequestFor(actor: CallerWith("bins:read"), dedicatedAccess: "users:write");

        var result = await CreateHandler().Handle(request, CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Caller.AccessNotCovered");
        result.FirstError.Type.Should().Be(ErrorType.Forbidden);
        await _identityProvider.DidNotReceiveWithAnyArgs().FindByLogin(default!, default);
    }
}
