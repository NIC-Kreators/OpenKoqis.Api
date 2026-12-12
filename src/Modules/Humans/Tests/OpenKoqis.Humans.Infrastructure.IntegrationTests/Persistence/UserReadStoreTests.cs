using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class UserReadStoreTests : HumansIntegrationTest
{
    private static async Task ArrangeAsync(HumansTestHost host, IEnumerable<Role>? roles = null, params User[] users)
    {
        await using var scope = host.NewScope();

        var roleRepository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        foreach (var role in roles ?? [])
            roleRepository.Add(role);

        foreach (var user in users)
            userRepository.Add(user);

        var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task<PaginatedResponseDto<UserDto>> GetUsersAsync(
        HumansTestHost host,
        UserFilter filter,
        PaginatedRequestDto pageRequest = default)
    {
        await using var scope = host.NewScope();

        return await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUsers(filter, pageRequest);
    }

    private static PaginatedRequestDto Page(uint page, uint pageSize) => PaginatedRequestDto.Create(page, pageSize).Value;

    private static async Task<User[]> NewUsersInCreationOrderAsync(int count)
    {
        var users = new User[count];

        for (var i = 0; i < count; i++)
        {
            users[i] = NewUser();
            await Task.Delay(5);
        }

        return users;
    }

    /// <summary>
    /// Every field of the user is mapped to the DTO, and the dedicated access is written as resource:permission strings.
    /// </summary>
    [Test]
    public async Task GetUserById_ExistingUser_MapsEveryField()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var user = NewUser(
            login: LoginOf(UniqueUsername()),
            roleId: role.Id,
            name: HumanNameOf("Aidar Nurlanov Bolatovich"),
            email: Email.Parse(UniqueEmail()).Value,
            phoneNumber: PhoneNumber.Parse(UniquePhoneNumber()).Value,
            dedicatedAccess: ["bin:read", "location:write"]);
        await ArrangeAsync(host, [role], user);

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(user.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.Id.Should().Be(user.Id);
        dto.IdentityId.Should().Be(user.IdentityId);
        dto.Login.Should().Be(user.Login.Value);
        dto.Email.Should().Be(user.Email!.Value);
        dto.PhoneNumber.Should().Be(user.PhoneNumber!.Value);
        dto.FullName.Should().Be(user.Name.FullName);
        dto.IsRoot.Should().BeFalse();
        dto.RoleId.Should().Be(role.Id);
        dto.RoleName.Should().Be(role.Name);
        dto.DedicatedAccess.Should().BeEquivalentTo(user.DedicatedAccess.Select(a => a.ToString()));
        dto.LocationId.Should().BeNull();
        dto.DeletedAt.Should().BeNull();
    }

    /// <summary>
    /// The root user is mapped with IsRoot set and without a role.
    /// </summary>
    [Test]
    public async Task GetUserById_RootUser_MapsIsRootWithoutRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var root = NewRoot();
        await ArrangeAsync(host, users: root);

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(root.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.IsRoot.Should().BeTrue();
        dto.RoleId.Should().BeNull();
        dto.RoleName.Should().BeNull();
    }

    /// <summary>
    /// A soft-deleted user is returned by id, with its deletion time.
    /// </summary>
    [Test]
    public async Task GetUserById_SoftDeletedUser_ReturnsUserWithDeletedAt()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await ArrangeAsync(host, users: user);

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(user.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.Id.Should().Be(user.Id);
        dto.DeletedAt.Should().NotBeNull();
        dto.DeletedAt!.Value.Should().BeCloseTo(user.DeletedAt!.Value, TimeSpan.FromMilliseconds(1));
    }

    /// <summary>
    /// An id that belongs to no user yields null.
    /// </summary>
    [Test]
    public async Task GetUserById_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewUser());

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetUserById(UserId.New());

        // Assert
        dto.Should().BeNull();
    }

    /// <summary>
    /// The active user linked to the identity id is returned together with the name of their role.
    /// </summary>
    [Test]
    public async Task GetActiveUserByIdentityId_ActiveUser_ReturnsUserWithRoleName()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var user = NewUser(roleId: role.Id);
        await ArrangeAsync(host, [role], user, NewUser());

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetActiveUserByIdentityId(user.IdentityId);

        // Assert
        dto.Should().NotBeNull();
        dto.Id.Should().Be(user.Id);
        dto.IdentityId.Should().Be(user.IdentityId);
        dto.RoleId.Should().Be(role.Id);
        dto.RoleName.Should().Be(role.Name);
    }

    /// <summary>
    /// An identity id that no user is linked to yields null.
    /// </summary>
    [Test]
    public async Task GetActiveUserByIdentityId_UnknownIdentityId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewUser());

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetActiveUserByIdentityId("identity-unknown");

        // Assert
        dto.Should().BeNull();
    }

    /// <summary>
    /// A soft-deleted user is not returned, even though their identity id matches.
    /// </summary>
    [Test]
    public async Task GetActiveUserByIdentityId_SoftDeletedUser_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var user = NewUser();
        user.Delete().IsError.Should().BeFalse();
        await ArrangeAsync(host, users: user);

        // Act
        UserDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().GetActiveUserByIdentityId(user.IdentityId);

        // Assert
        dto.Should().BeNull();
    }

    /// <summary>
    /// A user assigned to a role gets the role's name as RoleName.
    /// </summary>
    [Test]
    public async Task GetUsers_UserWithRole_ReturnsRoleName()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var user = NewUser(roleId: role.Id);
        await ArrangeAsync(host, [role], user);

        // Act
        var response = await GetUsersAsync(host, new UserFilter());

        // Assert
        var dto = response.Data.Should().ContainSingle().Subject;
        dto.RoleId.Should().Be(role.Id);
        dto.RoleName.Should().Be(role.Name);
    }

    /// <summary>
    /// A user without a role gets neither a role id nor a role name.
    /// </summary>
    [Test]
    public async Task GetUsers_UserWithoutRole_ReturnsNullRoleName()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewUser());

        // Act
        var response = await GetUsersAsync(host, new UserFilter());

        // Assert
        var dto = response.Data.Should().ContainSingle().Subject;
        dto.RoleId.Should().BeNull();
        dto.RoleName.Should().BeNull();
    }

    /// <summary>
    /// The search term is matched case-insensitively against a fragment of the full name.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchMatchesFullNameFragment_ReturnsOnlyMatchingUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var match = NewUser(name: HumanNameOf("Zxqwvone Petrov"));
        var other = NewUser(name: HumanNameOf("Marat Sadykov"));
        await ArrangeAsync(host, users: [match, other]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "XQWVO" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([match.Id]);
    }

    /// <summary>
    /// The search term is matched case-insensitively against a fragment of the login.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchMatchesLoginFragment_ReturnsOnlyMatchingUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var match = NewUser(login: LoginOf("findme-login"));
        var other = NewUser();
        await ArrangeAsync(host, users: [match, other]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "NDME-LO" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([match.Id]);
    }

    /// <summary>
    /// The search term is matched case-insensitively against a fragment of the contact email.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchMatchesEmailFragment_ReturnsOnlyMatchingUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var match = NewUser(email: Email.Parse("zebra.crossing@example.com").Value);
        var other = NewUser(email: Email.Parse(UniqueEmail()).Value);
        await ArrangeAsync(host, users: [match, other]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "BRA.CRO" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([match.Id]);
    }

    /// <summary>
    /// The search term is matched against a fragment of the phone number.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchMatchesPhoneNumberFragment_ReturnsOnlyMatchingUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var match = NewUser(phoneNumber: PhoneNumber.Parse("+77011234567").Value);
        var other = NewUser(phoneNumber: PhoneNumber.Parse("+77029876543").Value);
        await ArrangeAsync(host, users: [match, other]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "11234" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([match.Id]);
    }

    /// <summary>
    /// An underscore in the search term is a literal character, not a single-character wildcard.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchContainsUnderscore_MatchesItLiterally()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var literal = NewUser(email: Email.Parse("ab_cd@example.com").Value);
        var wildcardOnly = NewUser(email: Email.Parse("abxcd@example.com").Value);
        await ArrangeAsync(host, users: [literal, wildcardOnly]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "b_c" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([literal.Id]);
    }

    /// <summary>
    /// A percent sign in the search term is a literal character, not a wildcard for any sequence.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchContainsPercent_MatchesItLiterally()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var literal = NewUser(email: Email.Parse("ab%cd@example.com").Value);
        var wildcardOnly = NewUser(email: Email.Parse("abxxcd@example.com").Value);
        await ArrangeAsync(host, users: [literal, wildcardOnly]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "b%c" });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([literal.Id]);
    }

    /// <summary>
    /// A lone percent sign matches nothing when no searched field contains one.
    /// </summary>
    [Test]
    public async Task GetUsers_SearchIsPercentAndNoFieldContainsIt_ReturnsNothing()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: [NewUser(email: Email.Parse(UniqueEmail()).Value), NewUser()]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "%" });

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(0);
    }

    /// <summary>
    /// A null search term returns every active user.
    /// </summary>
    [Test]
    public async Task GetUsers_NullSearch_ReturnsEveryActiveUser()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(3);
        await ArrangeAsync(host, users: users);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = null });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo(users.Select(u => u.Id));
    }

    /// <summary>
    /// Filtering by role returns only the users assigned to that role.
    /// </summary>
    [Test]
    public async Task GetUsers_RoleIdFilter_ReturnsOnlyUsersOfThatRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var otherRole = NewRole();
        var inRole = NewUser(roleId: role.Id);
        var inOtherRole = NewUser(roleId: otherRole.Id);
        var withoutRole = NewUser();
        await ArrangeAsync(host, [role, otherRole], inRole, inOtherRole, withoutRole);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { RoleId = role.Id });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([inRole.Id]);
    }

    /// <summary>
    /// With IsDeleted false only active users are returned.
    /// </summary>
    [Test]
    public async Task GetUsers_IsDeletedFalse_ReturnsOnlyActiveUsers()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var active = NewUser();
        var deleted = NewUser();
        deleted.Delete().IsError.Should().BeFalse();
        await ArrangeAsync(host, users: [active, deleted]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { IsDeleted = false });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([active.Id]);
        response.Data.Single().DeletedAt.Should().BeNull();
    }

    /// <summary>
    /// With IsDeleted true only soft-deleted users are returned.
    /// </summary>
    [Test]
    public async Task GetUsers_IsDeletedTrue_ReturnsOnlySoftDeletedUsers()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var active = NewUser();
        var deleted = NewUser();
        deleted.Delete().IsError.Should().BeFalse();
        await ArrangeAsync(host, users: [active, deleted]);

        // Act
        var response = await GetUsersAsync(host, new UserFilter { IsDeleted = true });

        // Assert
        response.Data.Select(u => u.Id).Should().BeEquivalentTo([deleted.Id]);
        response.Data.Single().DeletedAt.Should().NotBeNull();
    }

    /// <summary>
    /// Users come back in creation order, oldest first, whatever order they were saved in.
    /// </summary>
    [Test]
    public async Task GetUsers_MultipleUsers_ReturnsOldestFirst()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(3);

        foreach (var user in users.Reverse())
            await ArrangeAsync(host, users: user);

        // Act
        var response = await GetUsersAsync(host, new UserFilter());

        // Assert
        response.Data.Select(u => u.Id).Should().Equal(users.Select(u => u.Id));
    }

    /// <summary>
    /// The first page holds the first users in creation order and PagesAvailable counts every page.
    /// </summary>
    [Test]
    public async Task GetUsers_FirstPage_ReturnsFirstUsersAndPagesAvailable()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(5);
        await ArrangeAsync(host, users: users);

        // Act
        var response = await GetUsersAsync(host, new UserFilter(), Page(1, 2));

        // Assert
        response.Data.Select(u => u.Id).Should().Equal(users[..2].Select(u => u.Id));
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// The last, partially filled page holds the remaining users.
    /// </summary>
    [Test]
    public async Task GetUsers_LastPage_ReturnsRemainingUsers()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(5);
        await ArrangeAsync(host, users: users);

        // Act
        var response = await GetUsersAsync(host, new UserFilter(), Page(3, 2));

        // Assert
        response.Data.Select(u => u.Id).Should().Equal([users[4].Id]);
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// A page past the end is empty while PagesAvailable still reports the real page count.
    /// </summary>
    [Test]
    public async Task GetUsers_PagePastTheEnd_ReturnsEmptyDataAndPagesAvailable()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(5);
        await ArrangeAsync(host, users: users);

        // Act
        var response = await GetUsersAsync(host, new UserFilter(), Page(4, 2));

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// When no user matches, the data is empty and no pages are available.
    /// </summary>
    [Test]
    public async Task GetUsers_NoMatchingUsers_ReturnsEmptyDataAndZeroPages()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewUser());

        // Act
        var response = await GetUsersAsync(host, new UserFilter { Search = "nobodyhasthisname" }, Page(1, 2));

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(0);
    }

    /// <summary>
    /// The default page request is page 1 with the default page size of 20.
    /// </summary>
    [Test]
    public async Task GetUsers_DefaultPageRequest_ReturnsFirstPageOfDefaultSize()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var users = await NewUsersInCreationOrderAsync(21);
        await ArrangeAsync(host, users: users);

        // Act
        var response = await GetUsersAsync(host, new UserFilter(), default);

        // Assert
        response.Data.Select(u => u.Id).Should().Equal(users[..20].Select(u => u.Id));
        response.PagesAvailable.Should().Be(2);
    }

    /// <summary>
    /// IsRootConfigured returns false when no root user exists, even if non-root users are persisted.
    /// </summary>
    [Test]
    public async Task IsRootConfigured_WithoutRootUser_ReturnsFalse()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewUser());

        // Act
        bool isConfigured;
        await using (var scope = host.NewScope())
            isConfigured = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().IsRootConfigured();

        // Assert
        isConfigured.Should().BeFalse();
    }

    /// <summary>
    /// IsRootConfigured returns true once a root user is persisted.
    /// </summary>
    [Test]
    public async Task IsRootConfigured_WithRootUser_ReturnsTrue()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, users: NewRoot());

        // Act
        bool isConfigured;
        await using (var scope = host.NewScope())
            isConfigured = await scope.ServiceProvider.GetRequiredService<IUserReadStore>().IsRootConfigured();

        // Assert
        isConfigured.Should().BeTrue();
    }
}
