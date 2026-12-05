using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Features.Users.Queries;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Application.UnitTests.Users;

public class GetCurrentUserQueryTests
{
    private const string IdentityId = "identity-1";

    private readonly IUserReadStore _userStore = Substitute.For<IUserReadStore>();
    private readonly IRoleReadStore _roleStore = Substitute.For<IRoleReadStore>();

    private GetCurrentUserQueryHandler CreateHandler() => new(_userStore, _roleStore);

    private static GetCurrentUserQueryRequest Request() => new() { IdentityId = IdentityId };

    private static UserDto UserOf(bool isRoot = false, RoleId? roleId = null, params string[] dedicatedAccess) => new()
    {
        Id = UserId.New(),
        IdentityId = IdentityId,
        Login = "ivan",
        FullName = "Ivan Ivanov",
        IsRoot = isRoot,
        RoleId = roleId,
        DedicatedAccess = dedicatedAccess,
    };

    private static RoleSummaryDto RoleOf(RoleId id, params string[] accesses) => new()
    {
        Id = id,
        Name = "Operators",
        Accesses = accesses,
        CreatedBy = UserId.New(),
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
        UsersCount = 1,
    };

    private static HashSet<Access> Parsed(IEnumerable<string> raw) => [.. raw.Select(Fixtures.AccessOf)];

    /// <summary>
    /// An identity without an active user yields a not-found-by-identity error.
    /// </summary>
    [Test]
    public async Task Handle_NoActiveUser_ReturnsNotFoundByIdentityError()
    {
        // Arrange
        _userStore.GetActiveUserByIdentityId(IdentityId, Arg.Any<CancellationToken>()).Returns((UserDto?)null);

        // Act
        var result = await CreateHandler().Handle(Request(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserFeatureErrors.NotFoundByIdentity(IdentityId).Code);
        result.FirstError.Type.Should().Be(ErrorType.NotFound);
    }

    /// <summary>
    /// The root user is returned with no listed access, and no role is looked up.
    /// </summary>
    [Test]
    public async Task Handle_RootUser_ReturnsEmptyEffectiveAccess()
    {
        // Arrange
        var user = UserOf(isRoot: true, dedicatedAccess: ["bins:read"]);
        _userStore.GetActiveUserByIdentityId(IdentityId, Arg.Any<CancellationToken>()).Returns(user);

        // Act
        var result = await CreateHandler().Handle(Request(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.User.Should().BeSameAs(user);
        result.Value.EffectiveAccess.Should().BeEmpty();
        await _roleStore.DidNotReceiveWithAnyArgs().GetRoleById(default, default);
    }

    /// <summary>
    /// A user without a role holds exactly their dedicated access.
    /// </summary>
    [Test]
    public async Task Handle_UserWithoutRole_ReturnsDedicatedAccessOnly()
    {
        // Arrange
        var user = UserOf(dedicatedAccess: ["bins:read", "users:read"]);
        _userStore.GetActiveUserByIdentityId(IdentityId, Arg.Any<CancellationToken>()).Returns(user);

        // Act
        var result = await CreateHandler().Handle(Request(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.EffectiveAccess.Should().Equal("bins:read", "users:read");
        await _roleStore.DidNotReceiveWithAnyArgs().GetRoleById(default, default);
    }

    /// <summary>
    /// Dedicated access and role access are merged per resource and the result is ordered by resource.
    /// </summary>
    [Test]
    public async Task Handle_UserWithRole_ReturnsMergedAccessOrderedByResource()
    {
        // Arrange
        var roleId = RoleId.New();
        var user = UserOf(roleId: roleId, dedicatedAccess: ["bins:read"]);
        _userStore.GetActiveUserByIdentityId(IdentityId, Arg.Any<CancellationToken>()).Returns(user);
        _roleStore.GetRoleById(roleId, Arg.Any<CancellationToken>()).Returns(RoleOf(roleId, "users:read", "bins:write"));

        // Act
        var result = await CreateHandler().Handle(Request(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.EffectiveAccess.Should().HaveCount(2);
        result.Value.EffectiveAccess[0].Should().StartWith("bins:");
        result.Value.EffectiveAccess[1].Should().Be("users:read");
        Parsed(result.Value.EffectiveAccess).Should().BeEquivalentTo(Parsed(["bins:read,write", "users:read"]));
    }

    /// <summary>
    /// A role id whose role no longer exists leaves only the dedicated access.
    /// </summary>
    [Test]
    public async Task Handle_RoleMissing_ReturnsDedicatedAccessOnly()
    {
        // Arrange
        var roleId = RoleId.New();
        var user = UserOf(roleId: roleId, dedicatedAccess: ["bins:read"]);
        _userStore.GetActiveUserByIdentityId(IdentityId, Arg.Any<CancellationToken>()).Returns(user);
        _roleStore.GetRoleById(roleId, Arg.Any<CancellationToken>()).Returns((RoleSummaryDto?)null);

        // Act
        var result = await CreateHandler().Handle(Request(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.EffectiveAccess.Should().Equal("bins:read");
    }
}
