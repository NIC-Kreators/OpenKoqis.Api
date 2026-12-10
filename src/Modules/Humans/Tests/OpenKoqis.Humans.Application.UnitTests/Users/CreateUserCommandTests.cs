using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Security;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class CreateUserCommandTests
{
    private const string ValidEmail = "ivan.contact@example.com";
    private const string ValidPhone = "+14155552671";

    private readonly IHumansUnitOfWork _unitOfWork = Substitute.For<IHumansUnitOfWork>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();
    private readonly IAccessProjection _accessProjection = Substitute.For<IAccessProjection>();

    private User? _added;

    public CreateUserCommandTests()
    {
        _userRepository.When(r => r.Add(Arg.Any<User>())).Do(c => _added = c.Arg<User>());
        _userRepository.IsIdentityLinked(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success.ToErrorOr());
        _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());
        _identityProvider.Delete(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Deleted>)Result.Deleted);
    }

    private CreateUserCommandHandler CreateHandler(bool isIdentityCreationAllowed = true)
        => new(
            _unitOfWork,
            _userRepository,
            _roleRepository,
            _identityProvider,
            _accessProjection,
            OptionsOf(isIdentityCreationAllowed),
            NullLogger<CreateUserCommandHandler>.Instance);

    private static CreateUserCommandRequest ValidRequest() => new()
    {
        Login = "ivan",
        FullName = "Ivan Ivanov",
        Password = "Secret#123",
        Email = ValidEmail,
        PhoneNumber = ValidPhone,
        RoleId = null,
        DedicatedAccess = ["bins:read"],
        Actor = CallerWith(),
    };

    private void GivenNoIdentity()
        => _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns((Identity?)null);

    private Identity GivenNewIdentityCanBeCreated(string id = "identity-new")
    {
        GivenNoIdentity();
        var identity = IdentityOf("ivan", id);
        _identityProvider.Create(Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Identity>)identity);
        return identity;
    }

    private Identity GivenExistingIdentity(string id = "identity-existing")
    {
        var identity = IdentityOf("ivan", id);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);
        return identity;
    }

    private Role GivenRole()
    {
        var role = RoleWith("bins:write");
        _roleRepository.GetRoleWithId(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        return role;
    }

    private Identity GivenDisabledIdentity(string id = "identity-disabled")
    {
        var identity = IdentityOf("ivan", id, isEnabled: false);
        _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);
        _identityProvider.SetPassword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());
        _identityProvider.SetEnabled(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success.ToErrorOr());
        return identity;
    }

    private async Task AssertNoIdentityMutations()
    {
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceive().SetPassword(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceive().SetEnabled(
            Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private void AssertNothingWritten()
    {
        _userRepository.DidNotReceive().Add(Arg.Any<User>());
        _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private void AssertNoIdentityProviderCalls()
        => _identityProvider.ReceivedCalls().Should().BeEmpty();

    /// <summary>
    /// A missing identity is created with the login and password, and the user is created, added, saved and projected.
    /// </summary>
    [Test]
    public async Task Handle_NewIdentity_CreatesIdentityAndUser()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        await _identityProvider.Received(1).Create(
            Arg.Is<Login>(l => l.Value == "ivan"), "Secret#123", Arg.Any<CancellationToken>());
        _added.Should().NotBeNull();
        _added!.IdentityId.Should().Be(identity.Id);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _accessProjection.Received(1).UserAccessChanged(_added, null, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// An existing, unlinked identity is used as is: the user takes its id and no identity is created.
    /// </summary>
    [Test]
    public async Task Handle_ExistingIdentity_UsesItWithoutCreating()
    {
        // Arrange
        var identity = GivenExistingIdentity();
        var request = new CreateUserCommandRequest
        {
            Login = "ivan",
            FullName = "Ivan Ivanov",
            Password = null,
            DedicatedAccess = ["bins:read"],
            Actor = CallerWith(),
        };
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        _added.Should().NotBeNull();
        _added!.IdentityId.Should().Be(identity.Id);
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Several invalid inputs are all reported together and no port is called.
    /// </summary>
    [Test]
    public async Task Handle_SeveralInvalidInputs_ReturnsAllErrorsAndCallsNoPort()
    {
        // Arrange
        var request = new CreateUserCommandRequest
        {
            Login = "",
            FullName = "",
            Email = "not-an-email",
            PhoneNumber = "not-a-phone",
            RoleId = default(RoleId),
            DedicatedAccess = ["bogus"],
            Actor = CallerWith(),
        };
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain(
        [
            "Login.Empty",
            "HumanName.WrongAmountOfWords",
            "Login.InvalidEmail",
            "Login.InvalidPhoneNumber",
            "User.EmptyRoleId",
        ]);
        result.Errors.Should().HaveCountGreaterThan(5, "the invalid access string is reported as well");
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        _identityProvider.ReceivedCalls().Should().BeEmpty();
        _userRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
        _accessProjection.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// An invalid login is reported as a validation error.
    /// </summary>
    [Test]
    public async Task Handle_EmptyLogin_ReturnsLoginError()
    {
        // Arrange
        var request = ValidRequest().WithLogin("");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("Login.Empty");
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// An invalid access string is reported by the parsing error of the access.
    /// </summary>
    [Test]
    public async Task Handle_InvalidAccessString_ReturnsAccessErrorAndCallsNoPort()
    {
        // Arrange
        var request = ValidRequest().WithAccess("bogus");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain(
            OpenKoqis.Shared.Kernel.Access.Access.Parse("bogus").FirstError.Code);
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// An empty dedicated access list is rejected.
    /// </summary>
    [Test]
    public async Task Handle_EmptyAccessList_ReturnsAtLeastOneAccessError()
    {
        // Arrange
        var request = ValidRequest().WithAccess();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("User.AtLeastOneAccessShouldBeDefined");
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// An empty role id is rejected without any lookup.
    /// </summary>
    [Test]
    public async Task Handle_EmptyRoleId_ReturnsEmptyRoleIdError()
    {
        // Arrange
        var request = ValidRequest().WithRole(default(RoleId));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("User.EmptyRoleId");
        await _roleRepository.DidNotReceive().GetRoleWithId(Arg.Any<RoleId>(), Arg.Any<CancellationToken>());
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// An invalid full name is rejected.
    /// </summary>
    [Test]
    public async Task Handle_InvalidFullName_ReturnsNameError()
    {
        // Arrange
        var request = ValidRequest().WithFullName("");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("HumanName.WrongAmountOfWords");
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// A role id that matches no role returns Role.NotFound and the identity provider is not touched.
    /// </summary>
    [Test]
    public async Task Handle_RoleNotFound_ReturnsRoleNotFoundWithoutIdentityProviderCall()
    {
        // Arrange
        var roleId = RoleId.New();
        _roleRepository.GetRoleWithId(roleId, Arg.Any<CancellationToken>()).Returns((Role?)null);
        var request = ValidRequest().WithRole(roleId);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Role.NotFound");
        await _roleRepository.Received(1).GetRoleWithId(roleId, Arg.Any<CancellationToken>());
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// An identity already linked to a user is rejected, and nothing is created, added or saved.
    /// </summary>
    [Test]
    public async Task Handle_IdentityAlreadyLinked_ReturnsIdentityAlreadyLinked()
    {
        // Arrange
        var identity = GivenExistingIdentity();
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(true);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithPassword(null), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("User.IdentityAlreadyLinked");
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// Any password for an existing identity is rejected, a blank one included; only <c>null</c> is accepted.
    /// </summary>
    [Test]
    [Arguments("Secret#123")]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_PasswordForExistingIdentity_ReturnsPasswordNotAllowed(string password)
    {
        // Arrange
        GivenExistingIdentity();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithPassword(password), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("User.PasswordNotAllowedForExistingIdentity");
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// A missing identity cannot be created when identity creation is not allowed.
    /// </summary>
    [Test]
    public async Task Handle_IdentityMissingAndCreationNotAllowed_ReturnsIdentityNotFound()
    {
        // Arrange
        GivenNoIdentity();
        var handler = CreateHandler(isIdentityCreationAllowed: false);

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("Identity.NotFound");
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// A new identity needs a non-blank password.
    /// </summary>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_IdentityMissingAndBlankPassword_ReturnsEmptyPassword(string? password)
    {
        // Arrange
        GivenNoIdentity();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithPassword(password), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain("Identity.EmptyPassword");
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// Errors of identity creation are returned as they are and nothing is added or saved.
    /// </summary>
    [Test]
    public async Task Handle_IdentityCreateFails_ReturnsProviderErrorsAndWritesNothing()
    {
        // Arrange
        GivenNoIdentity();
        _identityProvider.Create(Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Identity>)Error.Validation("Identity.WeakPassword", "Too weak."));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Should().ContainSingle().Which.Code.Should().Be("Identity.WeakPassword");
        AssertNothingWritten();
    }

    /// <summary>
    /// When saving fails, the errors are returned and the identity this call created is deleted.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAfterCreatingIdentity_ReturnsErrorsAndDeletesIdentity()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving fails but a user is linked to the created identity by then, the identity is kept.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAndIdentityLinkedAtCompensation_KeepsIdentity()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(true);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving throws, the same exception propagates and the created identity is deleted.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsAfterCreatingIdentity_RethrowsAndDeletesIdentity()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving throws and a user is linked to the created identity by then, the identity is kept.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsAndIdentityLinkedAtCompensation_RethrowsAndKeepsIdentity()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(true);
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A failed save with an identity that already existed never deletes that identity.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsWithExistingIdentity_DoesNotDeleteIdentity()
    {
        // Arrange
        GivenExistingIdentity();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithPassword(null), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A save that throws with an identity that already existed never deletes that identity.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsWithExistingIdentity_RethrowsAndDoesNotDeleteIdentity()
    {
        // Arrange
        GivenExistingIdentity();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest().WithPassword(null), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A compensation that returns errors does not replace the original save errors.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAndDeleteReturnsErrors_ReturnsOriginalSaveErrors()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        _identityProvider.Delete(identity.Id, Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Deleted>)Error.Failure("Idp.DeleteFailed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A compensation that throws does not replace the original save errors.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAndDeleteThrows_ReturnsOriginalSaveErrors()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        _identityProvider.Delete(identity.Id, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("idp down"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A compensation that throws does not replace the original save exception.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsAndDeleteThrows_RethrowsOriginalException()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        _identityProvider.Delete(identity.Id, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("idp down"));
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.Received(1).Delete(identity.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// No access projection happens when the save fails.
    /// </summary>
    [Test]
    public async Task Handle_SaveFails_DoesNotProject()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        await _accessProjection.DidNotReceive().UserAccessChanged(
            Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// No access projection happens when the save throws.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrows_DoesNotProject()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var handler = CreateHandler();
        var rethrown = false;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            rethrown = true;
        }

        // Assert
        rethrown.Should().BeTrue();
        await _accessProjection.DidNotReceive().UserAccessChanged(
            Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// The projection receives the saved user and the role that was looked up.
    /// </summary>
    [Test]
    public async Task Handle_RoleGiven_ProjectsSavedUserWithRole()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        var role = GivenRole();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithRole(role.Id), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        _added.Should().NotBeNull();
        _added!.RoleId.Should().Be(role.Id);
        await _accessProjection.Received(1).UserAccessChanged(_added, role, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Without a role id the projection receives a null role.
    /// </summary>
    [Test]
    public async Task Handle_NoRoleId_ProjectsWithNullRole()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        await _accessProjection.Received(1).UserAccessChanged(
            Arg.Is<User>(u => ReferenceEquals(u, _added)), null, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A projection that returns errors yields a single AccessProjectionFailed failure carrying the user id,
    /// and the created identity is not deleted.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionReturnsErrors_ReturnsAccessProjectionFailedAndKeepsIdentity()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Idp.Down"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be("User.AccessProjectionFailed");
        error.Type.Should().Be(ErrorType.Failure);
        _added.Should().NotBeNull();
        error.Metadata.Should().NotBeNull();
        error.Metadata![UserFeatureErrors.UserIdMetadataKey].Should().Be(_added!.Id.ToString());
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A projection that throws yields the same AccessProjectionFailed failure, no exception escapes,
    /// and the created identity is not deleted.
    /// </summary>
    [Test]
    public async Task Handle_ProjectionThrows_ReturnsAccessProjectionFailedAndKeepsIdentity()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        _accessProjection.UserAccessChanged(Arg.Any<User>(), Arg.Any<Role?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("idp down"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject;
        error.Code.Should().Be("User.AccessProjectionFailed");
        error.Type.Should().Be(ErrorType.Failure);
        _added.Should().NotBeNull();
        error.Metadata.Should().NotBeNull();
        error.Metadata![UserFeatureErrors.UserIdMetadataKey].Should().Be(_added!.Id.ToString());
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A successful creation returns a user DTO that reflects the created user.
    /// </summary>
    [Test]
    public async Task Handle_Success_ReturnsDtoReflectingCreatedUser()
    {
        // Arrange
        var identity = GivenNewIdentityCanBeCreated();
        var role = GivenRole();
        var request = ValidRequest().WithRole(role.Id).WithAccess("bins:read", "reports:write");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        var dto = result.Value.User;
        _added.Should().NotBeNull();
        dto.Id.Should().Be(_added!.Id);
        dto.IdentityId.Should().Be(identity.Id);
        dto.Login.Should().Be("ivan");
        dto.FullName.Should().Be("Ivan Ivanov");
        dto.Email.Should().Be(ValidEmail);
        dto.PhoneNumber.Should().Be(ValidPhone);
        dto.RoleId.Should().Be(role.Id);
        dto.DedicatedAccess.Should().BeEquivalentTo(["bins:read", "reports:write"]);
    }

    /// <summary>
    /// A disabled identity cannot be enabled when identity creation is not allowed: the call fails with
    /// Identity.Disabled and neither the provider is changed nor anything is added or saved.
    /// </summary>
    [Test]
    public async Task Handle_DisabledIdentityAndCreationNotAllowed_ReturnsDisabledAndChangesNothing()
    {
        // Arrange
        GivenDisabledIdentity();
        var handler = CreateHandler(isIdentityCreationAllowed: false);

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain(IdentityErrors.Disabled(LoginOf()).Code);
        await AssertNoIdentityMutations();
        AssertNothingWritten();
    }

    /// <summary>
    /// A disabled identity gets the password first and is enabled afterwards; the user is then created linked to it
    /// and saved, and no identity is created.
    /// </summary>
    [Test]
    public async Task Handle_DisabledIdentityAndCreationAllowed_SetsPasswordEnablesAndLinksUser()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        Received.InOrder(() =>
        {
            _identityProvider.SetPassword(identity.Id, "Secret#123", Arg.Any<CancellationToken>());
            _identityProvider.SetEnabled(identity.Id, true, Arg.Any<CancellationToken>());
        });
        _added.Should().NotBeNull();
        _added!.IdentityId.Should().Be(identity.Id);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceive().Create(
            Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A disabled identity needs a non-blank password to be enabled; nothing is changed or added otherwise.
    /// </summary>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_DisabledIdentityAndBlankPassword_ReturnsEmptyPassword(string? password)
    {
        // Arrange
        GivenDisabledIdentity();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithPassword(password), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain(IdentityErrors.EmptyPassword.Code);
        await AssertNoIdentityMutations();
        AssertNothingWritten();
    }

    /// <summary>
    /// A password the provider rejects returns its errors; the identity is not enabled and nothing is added or saved.
    /// </summary>
    [Test]
    public async Task Handle_DisabledIdentityAndSetPasswordFails_ReturnsProviderErrorsAndDoesNotEnable()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _identityProvider.SetPassword(identity.Id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Validation("Identity.WeakPassword", "Too weak."));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Should().ContainSingle().Which.Code.Should().Be("Identity.WeakPassword");
        await _identityProvider.DidNotReceive().SetEnabled(
            Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// When enabling fails, its errors are returned, nothing is added or saved and no compensation is attempted.
    /// </summary>
    [Test]
    public async Task Handle_DisabledIdentityAndSetEnabledFails_ReturnsProviderErrorsAndWritesNothing()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _identityProvider.SetEnabled(identity.Id, true, Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Idp.EnableFailed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Should().ContainSingle().Which.Code.Should().Be("Idp.EnableFailed");
        await _identityProvider.DidNotReceive().SetEnabled(
            Arg.Any<string>(), false, Arg.Any<CancellationToken>());
        AssertNothingWritten();
    }

    /// <summary>
    /// When saving fails after the identity was enabled, the errors are returned and the identity is disabled again
    /// without being deleted.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAfterEnablingIdentity_ReturnsErrorsAndDisablesIdentity()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, CancellationToken.None);
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving fails after the identity was enabled but a concurrent request linked its user to that identity
    /// by then, the identity stays enabled so that user can still sign in.
    /// </summary>
    [Test]
    public async Task Handle_SaveFailsAfterEnablingIdentityAndIdentityLinkedAtCompensation_KeepsIdentityEnabled()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(false, true);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.DidNotReceive().SetEnabled(identity.Id, false, Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When saving throws after the identity was enabled, the same exception propagates and the identity is disabled
    /// again without being deleted.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsAfterEnablingIdentity_RethrowsAndDisablesIdentity()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, CancellationToken.None);
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// When the save is cancelled after the identity was enabled, the cancellation propagates and the identity is
    /// disabled again with a token that is not cancelled.
    /// </summary>
    [Test]
    public async Task Handle_SaveCancelledAfterEnablingIdentity_RethrowsAndDisablesIdentityWithoutToken()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException(cts.Token));
        var handler = CreateHandler();
        OperationCanceledException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), cts.Token);
        }
        catch (OperationCanceledException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().NotBeNull();
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, CancellationToken.None);
        await _identityProvider.DidNotReceive().Delete(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A compensation that returns errors or throws does not replace the original save errors.
    /// </summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Handle_SaveFailsAndDisableFails_ReturnsOriginalSaveErrors(bool disableThrows)
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns((ErrorOr<Success>)Error.Failure("Db.Failed"));
        if (disableThrows)
            _identityProvider.SetEnabled(identity.Id, false, Arg.Any<CancellationToken>())
                .ThrowsAsync(new TimeoutException("idp down"));
        else
            _identityProvider.SetEnabled(identity.Id, false, Arg.Any<CancellationToken>())
                .Returns((ErrorOr<Success>)Error.Failure("Idp.DisableFailed"));
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().ContainSingle().Which.Should().Be("Db.Failed");
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, CancellationToken.None);
    }

    /// <summary>
    /// A compensation that throws does not replace the original save exception.
    /// </summary>
    [Test]
    public async Task Handle_SaveThrowsAndDisableThrows_RethrowsOriginalException()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        var exception = new InvalidOperationException("boom");
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(exception);
        _identityProvider.SetEnabled(identity.Id, false, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("idp down"));
        var handler = CreateHandler();
        InvalidOperationException? thrown = null;

        // Act
        try
        {
            await handler.Handle(ValidRequest(), CancellationToken.None);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        // Assert
        thrown.Should().BeSameAs(exception);
        await _identityProvider.Received(1).SetEnabled(identity.Id, false, CancellationToken.None);
    }

    /// <summary>
    /// A disabled identity that is already linked to a user is rejected before any change at the provider.
    /// </summary>
    [Test]
    public async Task Handle_DisabledIdentityAlreadyLinked_ReturnsIdentityAlreadyLinked()
    {
        // Arrange
        var identity = GivenDisabledIdentity();
        _userRepository.IsIdentityLinked(identity.Id, Arg.Any<CancellationToken>()).Returns(true);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.Errors.Select(e => e.Code).Should().Contain(UserErrors.IdentityAlreadyLinked(identity.Id).Code);
        await AssertNoIdentityMutations();
        AssertNothingWritten();
    }

    /// <summary>
    /// The response carries the name of the role the user was created with, and the user is not root.
    /// </summary>
    [Test]
    public async Task Handle_RoleGiven_ReturnsRoleNameAndNonRootUser()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        var role = GivenRole();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest().WithRole(role.Id), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.User.RoleName.Should().Be(role.Name);
        result.Value.User.IsRoot.Should().BeFalse();
    }

    /// <summary>
    /// Without a role the response has no role name.
    /// </summary>
    [Test]
    public async Task Handle_NoRoleId_ReturnsNullRoleName()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(ValidRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.User.RoleName.Should().BeNull();
    }

    private static CreateUserCommandRequest WithActorAndAccess(Caller actor, string[] access, RoleId? roleId = null)
        => new()
        {
            Login = "ivan",
            FullName = "Ivan Ivanov",
            Password = "Secret#123",
            DedicatedAccess = access,
            Actor = actor,
            RoleId = roleId,
        };

    /// <summary>
    /// A dedicated access the actor's own access does not cover fails with a single <c>Caller.AccessNotCovered</c>
    /// forbidden error, and neither the role repository, the identity provider nor any other port is called.
    /// </summary>
    [Test]
    public async Task Handle_DedicatedAccessNotCoveredByActor_ReturnsAccessNotCoveredAndCallsNoPort()
    {
        // Arrange
        var request = WithActorAndAccess(CallerWith("bins:read"), ["bins:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        result.Errors.Single().Code.Should().Be("Caller.AccessNotCovered");
        result.Errors.Single().Type.Should().Be(ErrorType.Forbidden);
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        AssertNoIdentityProviderCalls();
        _userRepository.ReceivedCalls().Should().BeEmpty();
        _unitOfWork.ReceivedCalls().Should().BeEmpty();
        _accessProjection.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// Every dedicated access the actor does not cover is reported as its own error.
    /// </summary>
    [Test]
    public async Task Handle_SeveralDedicatedAccessesNotCoveredByActor_ReturnsOneErrorEach()
    {
        // Arrange
        var request = WithActorAndAccess(CallerWith("bins:read"), ["bins:write", "users:read", "bins:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Caller.AccessNotCovered", "Caller.AccessNotCovered");
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }

    /// <summary>
    /// A role with an access the actor's own access does not cover fails with <c>Caller.AccessNotCovered</c>; the
    /// identity provider, repository, save and projection are not called.
    /// </summary>
    [Test]
    public async Task Handle_RoleAccessNotCoveredByActor_ReturnsAccessNotCoveredAndCallsNoWritePort()
    {
        // Arrange
        var role = GivenRole();
        var request = WithActorAndAccess(CallerWith("bins:read"), ["bins:read"], role.Id);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Caller.AccessNotCovered");
        AssertNoIdentityProviderCalls();
        _userRepository.ReceivedCalls().Should().BeEmpty();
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
        GivenNewIdentityCanBeCreated();
        var request = WithActorAndAccess(CallerWith("bins:*"), ["bins:read"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// The root actor needs no access of their own to hand out any access.
    /// </summary>
    [Test]
    public async Task Handle_RootActorWithoutAccess_Succeeds()
    {
        // Arrange
        GivenNewIdentityCanBeCreated();
        var request = WithActorAndAccess(RootCaller(), ["users:write"]);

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
        var request = WithActorAndAccess(CallerWith("bins:read"), ["bogus", "bins:write"]);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Equal("Access.InvalidAccessString");
        _roleRepository.ReceivedCalls().Should().BeEmpty();
        AssertNoIdentityProviderCalls();
        AssertNothingWritten();
    }
}

file static class RequestExtensions
{
    public static CreateUserCommandRequest WithLogin(this CreateUserCommandRequest r, string login) => Copy(r, login: login);

    public static CreateUserCommandRequest WithFullName(this CreateUserCommandRequest r, string name) => Copy(r, fullName: name);

    public static CreateUserCommandRequest WithPassword(this CreateUserCommandRequest r, string? password)
        => Copy(r, password: password, passwordSet: true);

    public static CreateUserCommandRequest WithRole(this CreateUserCommandRequest r, RoleId? roleId)
        => Copy(r, roleId: roleId, roleSet: true);

    public static CreateUserCommandRequest WithAccess(this CreateUserCommandRequest r, params string[] access)
        => Copy(r, access: access);

    private static CreateUserCommandRequest Copy(
        CreateUserCommandRequest r,
        string? login = null,
        string? fullName = null,
        string? password = null,
        bool passwordSet = false,
        RoleId? roleId = null,
        bool roleSet = false,
        string[]? access = null)
        => new()
        {
            Login = login ?? r.Login,
            FullName = fullName ?? r.FullName,
            Password = passwordSet ? password : r.Password,
            Email = r.Email,
            PhoneNumber = r.PhoneNumber,
            RoleId = roleSet ? roleId : r.RoleId,
            DedicatedAccess = access ?? r.DedicatedAccess,
            Actor = r.Actor,
        };
}
