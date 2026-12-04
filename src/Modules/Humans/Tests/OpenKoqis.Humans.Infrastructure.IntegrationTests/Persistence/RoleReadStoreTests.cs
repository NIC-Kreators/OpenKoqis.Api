using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Ids;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class RoleReadStoreTests : HumansIntegrationTest
{
    private static async Task ArrangeAsync(HumansTestHost host, IEnumerable<Role> roles, params User[] users)
    {
        await using var scope = host.NewScope();

        var roleRepository = scope.ServiceProvider.GetRequiredService<IRoleRepository>();
        var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        foreach (var role in roles)
            roleRepository.Add(role);

        foreach (var user in users)
            userRepository.Add(user);

        var saved = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
        saved.IsError.Should().BeFalse();
    }

    private static async Task<PaginatedResponseDto<RoleSummaryDto>> GetRolesAsync(
        HumansTestHost host,
        RoleFilter filter,
        PaginatedRequestDto pageRequest = default)
    {
        await using var scope = host.NewScope();

        return await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoles(filter, pageRequest);
    }

    private static PaginatedRequestDto Page(uint page, uint pageSize) => PaginatedRequestDto.Create(page, pageSize).Value;

    private static Role[] RolesNamed(params string[] names) => [.. names.Select(n => NewRole(n))];

    private static User ActiveUserOf(Role role) => NewUser(roleId: role.Id);

    private static User DeletedUserOf(Role role)
    {
        var user = NewUser(roleId: role.Id);
        user.Delete().IsError.Should().BeFalse();

        return user;
    }

    /// <summary>
    /// Every field of the role is mapped to the DTO, and the accesses are written as resource:permission strings.
    /// </summary>
    [Test]
    public async Task GetRoleById_ExistingRole_MapsEveryField()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var creator = UserId.New();
        var role = NewRole(createdBy: creator, accesses: ["bin:read", "location:write"]);
        await ArrangeAsync(host, [role]);

        // Act
        RoleSummaryDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoleById(role.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.Id.Should().Be(role.Id);
        dto.Name.Should().Be(role.Name);
        dto.Accesses.Should().BeEquivalentTo(role.Accesses.Select(a => a.ToString()));
        dto.CreatedBy.Should().Be(creator);
        dto.CreatedAt.Should().BeCloseTo(role.CreatedAt, TimeSpan.FromMilliseconds(1));
        dto.UpdatedAt.Should().BeCloseTo(role.UpdatedAt, TimeSpan.FromMilliseconds(1));
        dto.UsersCount.Should().Be(0);
    }

    /// <summary>
    /// An id that belongs to no role yields null.
    /// </summary>
    [Test]
    public async Task GetRoleById_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, [NewRole()]);

        // Act
        RoleSummaryDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoleById(RoleId.New());

        // Assert
        dto.Should().BeNull();
    }

    /// <summary>
    /// The users count of a single role counts active users only, not soft-deleted ones.
    /// </summary>
    [Test]
    public async Task GetRoleById_RoleWithActiveAndDeletedUsers_CountsActiveUsersOnly()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        await ArrangeAsync(host, [role], ActiveUserOf(role), ActiveUserOf(role), DeletedUserOf(role));

        // Act
        RoleSummaryDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoleById(role.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.UsersCount.Should().Be(2);
    }

    /// <summary>
    /// A role without users has a users count of zero.
    /// </summary>
    [Test]
    public async Task GetRoleById_RoleWithoutUsers_HasZeroUsersCount()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var role = NewRole();
        var other = NewRole();
        await ArrangeAsync(host, [role, other], ActiveUserOf(other));

        // Act
        RoleSummaryDto? dto;
        await using (var scope = host.NewScope())
            dto = await scope.ServiceProvider.GetRequiredService<IRoleReadStore>().GetRoleById(role.Id);

        // Assert
        dto.Should().NotBeNull();
        dto.UsersCount.Should().Be(0);
    }

    /// <summary>
    /// The users count of each listed role counts that role's active users only.
    /// </summary>
    [Test]
    public async Task GetRoles_RolesWithUsers_CountActiveUsersPerRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var busy = NewRole("Busy");
        var empty = NewRole("Empty");
        var onlyDeleted = NewRole("Gone");
        await ArrangeAsync(
            host,
            [busy, empty, onlyDeleted],
            ActiveUserOf(busy),
            ActiveUserOf(busy),
            DeletedUserOf(busy),
            DeletedUserOf(onlyDeleted));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter());

        // Assert
        response.Data.ToDictionary(r => r.Id, r => r.UsersCount).Should().BeEquivalentTo(
            new Dictionary<RoleId, int>
            {
                [busy.Id] = 2,
                [empty.Id] = 0,
                [onlyDeleted.Id] = 0,
            });
    }

    /// <summary>
    /// The search term is matched case-insensitively as a fragment of the role name.
    /// </summary>
    [Test]
    public async Task GetRoles_SearchMatchesNameFragment_ReturnsOnlyMatchingRoles()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var roles = RolesNamed("Operators", "Developers", "Auditors", "Managers");
        await ArrangeAsync(host, roles);

        // Act
        var response = await GetRolesAsync(host, new RoleFilter { Search = "OPE" });

        // Assert
        response.Data.Select(r => r.Name).Should().Equal("Developers", "Operators");
    }

    /// <summary>
    /// Underscore and percent in the search term are literal characters, so they match no letters-only role name.
    /// </summary>
    [Test]
    [Arguments("_")]
    [Arguments("%")]
    [Arguments("A_p")]
    [Arguments("Al%")]
    public async Task GetRoles_SearchContainsWildcardCharacter_MatchesItLiterally(string search)
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("Alpha", "Beta", "Gamma"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter { Search = search });

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(0);
    }

    /// <summary>
    /// A null search term returns every role.
    /// </summary>
    [Test]
    public async Task GetRoles_NullSearch_ReturnsEveryRole()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var roles = RolesNamed("Alpha", "Beta", "Gamma");
        await ArrangeAsync(host, roles);

        // Act
        var response = await GetRolesAsync(host, new RoleFilter { Search = null });

        // Assert
        response.Data.Select(r => r.Id).Should().BeEquivalentTo(roles.Select(r => r.Id));
    }

    /// <summary>
    /// Roles are ordered by name ignoring case, not by ordinal character value or insertion order.
    /// </summary>
    [Test]
    public async Task GetRoles_MixedCaseNames_OrdersByNameIgnoringCase()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("beta", "Alpha", "gamma"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter());

        // Assert
        response.Data.Select(r => r.Name).Should().Equal("Alpha", "beta", "gamma");
    }

    /// <summary>
    /// The first page holds the first roles by name and PagesAvailable counts every page.
    /// </summary>
    [Test]
    public async Task GetRoles_FirstPage_ReturnsFirstRolesAndPagesAvailable()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("Echo", "Alpha", "Delta", "Bravo", "Charlie"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter(), Page(1, 2));

        // Assert
        response.Data.Select(r => r.Name).Should().Equal("Alpha", "Bravo");
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// The last, partially filled page holds the remaining roles.
    /// </summary>
    [Test]
    public async Task GetRoles_LastPage_ReturnsRemainingRoles()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("Echo", "Alpha", "Delta", "Bravo", "Charlie"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter(), Page(3, 2));

        // Assert
        response.Data.Select(r => r.Name).Should().Equal("Echo");
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// A page past the end is empty while PagesAvailable still reports the real page count.
    /// </summary>
    [Test]
    public async Task GetRoles_PagePastTheEnd_ReturnsEmptyDataAndPagesAvailable()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("Echo", "Alpha", "Delta", "Bravo", "Charlie"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter(), Page(4, 2));

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(3);
    }

    /// <summary>
    /// When no role matches, the data is empty and no pages are available.
    /// </summary>
    [Test]
    public async Task GetRoles_NoMatchingRoles_ReturnsEmptyDataAndZeroPages()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await ArrangeAsync(host, RolesNamed("Alpha"));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter { Search = "zzz" }, Page(1, 2));

        // Assert
        response.Data.Should().BeEmpty();
        response.PagesAvailable.Should().Be(0);
    }

    /// <summary>
    /// The default page request is page 1 with the default page size of 20.
    /// </summary>
    [Test]
    public async Task GetRoles_DefaultPageRequest_ReturnsFirstPageOfDefaultSize()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var names = Enumerable.Range(0, 21).Select(i => $"Role{(char)('a' + i)}").ToArray();
        await ArrangeAsync(host, RolesNamed(names));

        // Act
        var response = await GetRolesAsync(host, new RoleFilter(), default);

        // Assert
        response.Data.Select(r => r.Name).Should().Equal(names[..20]);
        response.PagesAvailable.Should().Be(2);
    }
}
