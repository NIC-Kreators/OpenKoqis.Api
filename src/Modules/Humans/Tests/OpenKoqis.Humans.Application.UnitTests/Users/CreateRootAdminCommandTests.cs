using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Services;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class CreateRootAdminCommandTests
{
    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();
    private readonly ILockManager _lockManager = Substitute.For<ILockManager>();
    private readonly IOptionsMonitor<HumansOptions> _options = Substitute.For<IOptionsMonitor<HumansOptions>>();

    private CreateRootAdminCommandHandler CreateHandler() => new(
        _unitOfWork,
        _userRepository,
        _identityProvider,
        _lockManager,
        _options,
        NullLogger<CreateRootAdminCommandHandler>.Instance);

    private void SetupLockAcquired()
        => _lockManager.AcquireLockAsync(Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(Guid.NewGuid());

    private void SetupOptions(bool allowCreation = true)
        => _options.CurrentValue.Returns(new HumansOptions { IsIdentityCreationAllowed = allowCreation });

    private static CreateRootAdminCommandRequest RequestFor(string login = "rootadmin", string fullName = "Root Admin", string? email = null)
        => new() { Login = login, FullName = fullName, Email = email };

    [Test]
    public async Task Handle_NewIdentityAllowed_CreatesIdentitySavesRootAndReturnsInvite()
    {
        SetupLockAcquired();
        SetupOptions(true);
        var identity = IdentityOf("idp-root", "rootadmin");
        var invite = new InviteDto("flow-1", "123456", DateTimeOffset.UtcNow.AddHours(24));
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns((Identity?)null);
        _identityProvider.Create(Arg.Any<Login>(), Arg.Any<Email?>(), Arg.Any<CancellationToken>()).Returns(identity);
        _identityProvider.CreateInvite(identity.Id, Arg.Any<CancellationToken>()).Returns(invite);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.User.IsRoot.Should().BeTrue();
        result.Value.User.IdentityId.Should().Be(identity.Id);
        result.Value.Invite.Should().Be(invite);
        _userRepository.Received(1).Add(Arg.Is<User>(u => u.IsRoot && u.IdentityId == identity.Id));
    }

    [Test]
    public async Task Handle_ExistingEnabledIdentity_LinksWithoutCreatingInvite()
    {
        SetupLockAcquired();
        SetupOptions(false);
        var identity = IdentityOf("idp-existing", "rootadmin");
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.User.IdentityId.Should().Be(identity.Id);
        result.Value.Invite.Should().BeNull();
        await _identityProvider.DidNotReceiveWithAnyArgs().Create(default!, default, default);
        await _identityProvider.DidNotReceiveWithAnyArgs().CreateInvite(default!, default);
    }

    [Test]
    public async Task Handle_SaveFailsAfterCreatingIdentity_DeletesCreatedIdentity()
    {
        SetupLockAcquired();
        SetupOptions(true);
        var identity = IdentityOf("idp-root", "rootadmin");
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);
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
    public async Task Handle_RootAlreadyExists_ReturnsConflictWithoutCallingProvider()
    {
        SetupLockAcquired();
        SetupOptions(true);
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(true);

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("User.RootAlreadyExists");
        await _identityProvider.DidNotReceiveWithAnyArgs().FindByLogin(default!, default);
    }

    [Test]
    public async Task Handle_UnknownIdentityWhenCreationDisallowed_ReturnsNotFound()
    {
        SetupLockAcquired();
        SetupOptions(false);
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns((Identity?)null);

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Identity.NotFound");
    }

    [Test]
    public async Task Handle_DisabledExistingIdentity_ReturnsDisabledConflict()
    {
        SetupLockAcquired();
        SetupOptions(true);
        var identity = IdentityOf("rootadmin", "idp-disabled", isEnabled: false);
        _userRepository.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);

        var result = await CreateHandler().Handle(RequestFor(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(IdentityErrors.Disabled(identity.Login));
    }
}
