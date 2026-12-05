using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class UserRepositoryTests : HumansIntegrationTest
{
    private static async Task SaveAsync(HumansTestHost host, params User[] users)
    {
        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        foreach (var user in users)
            repository.Add(user);

        var saved = await unitOfWork.SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task SaveRoleAsync(HumansTestHost host, params OpenKoqis.Humans.Domain.Roles.Role[] roles)
    {
        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        foreach (var role in roles)
            repository.Add(role);

        var saved = await unitOfWork.SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task<User?> LoadAsync(HumansTestHost host, UserId id)
    {
        await using var scope = host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetUserWithIdIncludingDeleted(id);
    }

    private static async Task<User> LoadRequiredAsync(HumansTestHost host, UserId id)
    {
        var user = await LoadAsync(host, id);
        user.Should().NotBeNull();
        return user!;
    }

    /// <summary>
    /// A user with a username login keeps its login value and kind, and has no contact email or phone number.
    /// </summary>
    [Test]
    public async Task GetUser_UsernameLogin_RoundTripsLoginAndNoContacts()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(LoginOf(UniqueUsername()));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<Username>();
        loaded.Login.Value.Should().Be(user.Login.Value);
        loaded.Email.Should().BeNull();
        loaded.PhoneNumber.Should().BeNull();
    }

    /// <summary>
    /// A user with an email login keeps its login value and kind, and its contact email defaults to the login.
    /// </summary>
    [Test]
    public async Task GetUser_EmailLogin_RoundTripsLoginAndDefaultEmail()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(LoginOf(UniqueEmail()));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<Email>();
        loaded.Login.Value.Should().Be(user.Login.Value);
        loaded.Email.Should().NotBeNull();
        loaded.Email!.Value.Should().Be(user.Login.Value);
        loaded.PhoneNumber.Should().BeNull();
    }

    /// <summary>
    /// A user with a phone login keeps its login value and kind, and its contact phone number defaults to the login.
    /// </summary>
    [Test]
    public async Task GetUser_PhoneLogin_RoundTripsLoginAndDefaultPhoneNumber()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(LoginOf(UniquePhoneNumber()));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<PhoneNumber>();
        loaded.Login.Value.Should().Be(user.Login.Value);
        loaded.PhoneNumber.Should().NotBeNull();
        loaded.PhoneNumber!.Value.Should().Be(user.Login.Value);
        loaded.Email.Should().BeNull();
    }

    /// <summary>
    /// Explicitly given contact email and phone number are persisted next to a username login.
    /// </summary>
    [Test]
    public async Task GetUser_ExplicitContactsWithUsernameLogin_RoundTripsContacts()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var email = Email.Parse(UniqueEmail()).Value;
        var phoneNumber = PhoneNumber.Parse(UniquePhoneNumber()).Value;
        var user = NewUser(LoginOf(UniqueUsername()), email: email, phoneNumber: phoneNumber);
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<Username>();
        loaded.Email.Should().Be(email);
        loaded.PhoneNumber.Should().Be(phoneNumber);
    }

    /// <summary>
    /// An explicit contact phone number is persisted next to an email login, whose contact email stays the login.
    /// </summary>
    [Test]
    public async Task GetUser_ExplicitPhoneWithEmailLogin_RoundTripsBothContacts()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var phoneNumber = PhoneNumber.Parse(UniquePhoneNumber()).Value;
        var user = NewUser(LoginOf(UniqueEmail()), phoneNumber: phoneNumber);
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<Email>();
        loaded.Email!.Value.Should().Be(user.Login.Value);
        loaded.PhoneNumber.Should().Be(phoneNumber);
    }

    /// <summary>
    /// An explicit contact email is persisted next to a phone login, whose contact phone number stays the login.
    /// </summary>
    [Test]
    public async Task GetUser_ExplicitEmailWithPhoneLogin_RoundTripsBothContacts()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var email = Email.Parse(UniqueEmail()).Value;
        var user = NewUser(LoginOf(UniquePhoneNumber()), email: email);
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Login.Should().BeOfType<PhoneNumber>();
        loaded.PhoneNumber!.Value.Should().Be(user.Login.Value);
        loaded.Email.Should().Be(email);
    }

    /// <summary>
    /// Id, identity id, name, role id, dedicated access, root flag, timestamps and location of a regular user survive
    /// a round-trip; a multi-permission access and a wildcard access are kept as they are.
    /// </summary>
    [Test]
    public async Task GetUser_RegularUser_RoundTripsEveryField()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        await SaveRoleAsync(host, role);
        var user = NewUser(
            identityId: $"identity-{Guid.NewGuid()}",
            roleId: role.Id,
            name: HumanNameOf("Ivan Petrov Sergeevich"),
            dedicatedAccess: ["bin:read,write", "device:*"]);
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Id.Should().Be(user.Id);
        loaded.IdentityId.Should().Be(user.IdentityId);
        loaded.RoleId.Should().Be(role.Id);
        loaded.IsRoot.Should().BeFalse();
        loaded.LocationId.Should().BeNull();
        loaded.DeletedAt.Should().BeNull();
        loaded.CreatedAt.Should().BeCloseTo(user.CreatedAt, TimeSpan.FromMilliseconds(1));
        loaded.UpdatedAt.Should().BeCloseTo(user.UpdatedAt, TimeSpan.FromMilliseconds(1));
        loaded.DedicatedAccess.SetEquals(AccessesOf("bin:read,write", "device:*")).Should().BeTrue();
    }

    /// <summary>
    /// A one-word name round-trips with only the first name set.
    /// </summary>
    [Test]
    public async Task GetUser_OneWordName_RoundTripsFirstNameOnly()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(name: HumanNameOf("Ivan"));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Name.FirstName.Should().Be("Ivan");
        loaded.Name.LastName.Should().BeNull();
        loaded.Name.MiddleName.Should().BeNull();
    }

    /// <summary>
    /// A two-word name round-trips with first and last names set and no middle name.
    /// </summary>
    [Test]
    public async Task GetUser_TwoWordName_RoundTripsFirstAndLastName()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(name: HumanNameOf("Ivan Petrov"));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Name.FirstName.Should().Be("Ivan");
        loaded.Name.LastName.Should().Be("Petrov");
        loaded.Name.MiddleName.Should().BeNull();
    }

    /// <summary>
    /// A three-word name round-trips with first, last and middle names set.
    /// </summary>
    [Test]
    public async Task GetUser_ThreeWordName_RoundTripsAllNameParts()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(name: HumanNameOf("Ivan Petrov Sergeevich"));
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.Name.FirstName.Should().Be("Ivan");
        loaded.Name.LastName.Should().Be("Petrov");
        loaded.Name.MiddleName.Should().Be("Sergeevich");
    }

    /// <summary>
    /// A user without a role round-trips with a null role id.
    /// </summary>
    [Test]
    public async Task GetUser_WithoutRole_RoundTripsNullRoleId()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(roleId: null);
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadRequiredAsync(host, user.Id);

        // Assert
        loaded.RoleId.Should().BeNull();
    }

    /// <summary>
    /// The root user round-trips as root, with no role and an empty dedicated access.
    /// </summary>
    [Test]
    public async Task GetUser_Root_RoundTripsAsRootWithoutRoleAndAccess()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var root = NewRoot();
        await SaveAsync(host, root);

        // Act
        var loaded = await LoadRequiredAsync(host, root.Id);

        // Assert
        loaded.IsRoot.Should().BeTrue();
        loaded.RoleId.Should().BeNull();
        loaded.DedicatedAccess.Should().BeEmpty();
        loaded.Login.Value.Should().Be(root.Login.Value);
        loaded.IdentityId.Should().Be(root.IdentityId);
    }

    /// <summary>
    /// GetUserWithId returns null for an id no user has.
    /// </summary>
    [Test]
    public async Task GetUserWithId_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        await using var scope = host.NewScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetUserWithId(UserId.New());

        // Assert
        loaded.Should().BeNull();
    }

    /// <summary>
    /// GetUserWithId returns null for a soft-deleted user.
    /// </summary>
    [Test]
    public async Task GetUserWithId_SoftDeletedUser_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetUserWithId(user.Id);

        // Assert
        loaded.Should().BeNull();
    }

    /// <summary>
    /// GetUserWithId returns an active user.
    /// </summary>
    [Test]
    public async Task GetUserWithId_ActiveUser_ReturnsUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetUserWithId(user.Id);

        // Assert
        loaded.Should().NotBeNull();
        loaded!.Id.Should().Be(user.Id);
    }

    /// <summary>
    /// GetUserWithIdIncludingDeleted returns a soft-deleted user with its DeletedAt set.
    /// </summary>
    [Test]
    public async Task GetUserWithIdIncludingDeleted_SoftDeletedUser_ReturnsUserWithDeletedAt()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await SaveAsync(host, user);

        // Act
        var loaded = await LoadAsync(host, user.Id);

        // Assert
        loaded.Should().NotBeNull();
        loaded!.DeletedAt.Should().NotBeNull();
        loaded.DeletedAt!.Value.Should().BeCloseTo(user.DeletedAt!.Value, TimeSpan.FromMilliseconds(1));
    }

    /// <summary>
    /// GetUserWithIdIncludingDeleted returns null for an id no user has.
    /// </summary>
    [Test]
    public async Task GetUserWithIdIncludingDeleted_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        var loaded = await LoadAsync(host, UserId.New());

        // Assert
        loaded.Should().BeNull();
    }

    /// <summary>
    /// A user loaded through the repository is tracked: renaming it, changing its email and its dedicated access, then
    /// saving persists the changes and advances UpdatedAt.
    /// </summary>
    [Test]
    public async Task SaveChanges_LoadedUserModified_PersistsChanges()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser(name: HumanNameOf("Ivan Petrov"));
        await SaveAsync(host, user);
        var newEmail = Email.Parse(UniqueEmail()).Value;
        var newName = HumanNameOf("Petr Sidorov Ivanovich");

        // Act
        await using (var scope = host.NewScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var tracked = await repository.GetUserWithId(user.Id);
            tracked.Should().NotBeNull();
            tracked!.Rename(newName).IsError.Should().BeFalse();
            tracked.UpdateEmail(newEmail).IsError.Should().BeFalse();
            tracked.UpdateDedicatedAccess(AccessesOf("user:read", "device:*"), null).IsError.Should().BeFalse();

            var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
            saved.IsError.Should().BeFalse();
        }

        // Assert
        var loaded = await LoadRequiredAsync(host, user.Id);
        loaded.Name.FirstName.Should().Be("Petr");
        loaded.Name.LastName.Should().Be("Sidorov");
        loaded.Name.MiddleName.Should().Be("Ivanovich");
        loaded.Email.Should().Be(newEmail);
        loaded.DedicatedAccess.SetEquals(AccessesOf("user:read", "device:*")).Should().BeTrue();
        loaded.UpdatedAt.Should().BeAfter(user.UpdatedAt);
    }

    /// <summary>
    /// GetActiveUsersWithRole returns exactly the active users of the role, leaving out soft-deleted users of that
    /// role, users of another role and users without a role.
    /// </summary>
    [Test]
    public async Task GetActiveUsersWithRole_MixedUsers_ReturnsOnlyActiveUsersOfTheRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var otherRole = NewRole();
        await SaveRoleAsync(host, role, otherRole);
        var first = NewUser(roleId: role.Id);
        var second = NewUser(roleId: role.Id);
        var deleted = NewUser(roleId: role.Id);
        deleted.Delete().IsError.Should().BeFalse();
        var ofOtherRole = NewUser(roleId: otherRole.Id);
        var withoutRole = NewUser();
        await SaveAsync(host, first, second, deleted, ofOtherRole, withoutRole);

        // Act
        await using var scope = host.NewScope();
        var users = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetActiveUsersWithRole(role.Id);

        // Assert
        users.Select(u => u.Id).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    /// <summary>
    /// GetActiveUsersWithRole returns an empty list for a role nobody has.
    /// </summary>
    [Test]
    public async Task GetActiveUsersWithRole_RoleWithoutUsers_ReturnsEmpty()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        await SaveRoleAsync(host, role);

        // Act
        await using var scope = host.NewScope();
        var users = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetActiveUsersWithRole(role.Id);

        // Assert
        users.Should().BeEmpty();
    }

    /// <summary>
    /// IsRootAlreadyExists is false while the database holds no root.
    /// </summary>
    [Test]
    public async Task IsRootAlreadyExists_EmptyDatabase_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();

        // Act
        await using var scope = host.NewScope();
        var exists = await scope.ServiceProvider.GetRequiredService<IUserRepository>().IsRootAlreadyExists();

        // Assert
        exists.Should().BeFalse();
    }

    /// <summary>
    /// IsRootAlreadyExists is false while only regular users are persisted.
    /// </summary>
    [Test]
    public async Task IsRootAlreadyExists_OnlyRegularUsers_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await SaveAsync(host, NewUser());

        // Act
        await using var scope = host.NewScope();
        var exists = await scope.ServiceProvider.GetRequiredService<IUserRepository>().IsRootAlreadyExists();

        // Assert
        exists.Should().BeFalse();
    }

    /// <summary>
    /// IsRootAlreadyExists is true once a root user is saved.
    /// </summary>
    [Test]
    public async Task IsRootAlreadyExists_RootSaved_ReturnsTrue()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await SaveAsync(host, NewRoot());

        // Act
        await using var scope = host.NewScope();
        var exists = await scope.ServiceProvider.GetRequiredService<IUserRepository>().IsRootAlreadyExists();

        // Assert
        exists.Should().BeTrue();
    }

    /// <summary>
    /// IsIdentityLinked is true for the identity id of an active user.
    /// </summary>
    [Test]
    public async Task IsIdentityLinked_ActiveUserIdentity_ReturnsTrue()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>().IsIdentityLinked(user.IdentityId);

        // Assert
        linked.Should().BeTrue();
    }

    /// <summary>
    /// IsIdentityLinked is true for the identity id of a soft-deleted user.
    /// </summary>
    [Test]
    public async Task IsIdentityLinked_SoftDeletedUserIdentity_ReturnsTrue()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>().IsIdentityLinked(user.IdentityId);

        // Assert
        linked.Should().BeTrue();
    }

    /// <summary>
    /// IsIdentityLinked is false for an identity id no user has.
    /// </summary>
    [Test]
    public async Task IsIdentityLinked_UnknownIdentity_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await SaveAsync(host, NewUser());

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .IsIdentityLinked($"identity-{Guid.NewGuid()}");

        // Assert
        linked.Should().BeFalse();
    }

    /// <summary>
    /// IsIdentityLinkedToActiveUser is true for the identity id of an active user.
    /// </summary>
    [Test]
    public async Task IsIdentityLinkedToActiveUser_ActiveUserIdentity_ReturnsTrue()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .IsIdentityLinkedToActiveUser(user.IdentityId);

        // Assert
        linked.Should().BeTrue();
    }

    /// <summary>
    /// IsIdentityLinkedToActiveUser is false for an identity id no user has.
    /// </summary>
    [Test]
    public async Task IsIdentityLinkedToActiveUser_UnknownIdentity_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await SaveAsync(host, NewUser());

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .IsIdentityLinkedToActiveUser($"identity-{Guid.NewGuid()}");

        // Assert
        linked.Should().BeFalse();
    }

    /// <summary>
    /// IsIdentityLinkedToActiveUser is false when the only user linked to the identity is soft-deleted.
    /// </summary>
    [Test]
    public async Task IsIdentityLinkedToActiveUser_SoftDeletedUserIdentity_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await SaveAsync(host, user);

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .IsIdentityLinkedToActiveUser(user.IdentityId);

        // Assert
        linked.Should().BeFalse();
    }

    /// <summary>
    /// GetLinkedIdentityIds returns exactly the given identity ids that are linked, soft-deleted users' ones included
    /// and unknown ones left out.
    /// </summary>
    [Test]
    public async Task GetLinkedIdentityIds_MixedIds_ReturnsOnlyLinkedOnes()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var active = NewUser();
        var deleted = NewUser();
        deleted.Delete().IsError.Should().BeFalse();
        var notRequested = NewUser();
        await SaveAsync(host, active, deleted, notRequested);
        var unknown = $"identity-{Guid.NewGuid()}";

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .GetLinkedIdentityIds([active.IdentityId, deleted.IdentityId, unknown]);

        // Assert
        linked.Should().BeEquivalentTo([active.IdentityId, deleted.IdentityId]);
    }

    /// <summary>
    /// GetLinkedIdentityIds returns an empty set for empty input.
    /// </summary>
    [Test]
    public async Task GetLinkedIdentityIds_EmptyInput_ReturnsEmptySet()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await SaveAsync(host, NewUser());

        // Act
        await using var scope = host.NewScope();
        var linked = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetLinkedIdentityIds([]);

        // Assert
        linked.Should().BeEmpty();
    }
}
