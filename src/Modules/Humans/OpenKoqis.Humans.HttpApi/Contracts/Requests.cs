namespace OpenKoqis.Humans.HttpApi.Contracts;

/// <summary>
/// Creates the root administrator.
/// </summary>
/// <param name="SetupToken">The root setup token proving the caller may create the root administrator.</param>
/// <param name="Login">The login of the root administrator.</param>
/// <param name="FullName">The full name of the root administrator.</param>
/// <param name="Password">The initial password.</param>
public sealed record CreateRootAdminRequest(string SetupToken, string Login, string FullName, string Password);

/// <summary>
/// Signs a user in with a login and password.
/// </summary>
public sealed record SignInRequest(string Login, string Password);

/// <summary>
/// Exchanges a refresh token for a new token pair.
/// </summary>
public sealed record RefreshTokensRequest(string RefreshToken);

/// <summary>
/// Ends the session a refresh token belongs to.
/// </summary>
public sealed record SignOutRequest(string RefreshToken);

/// <summary>
/// Creates a user.
/// </summary>
/// <param name="Login">The login of the new user.</param>
/// <param name="FullName">The full name of the new user.</param>
/// <param name="Password">The initial password.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="PhoneNumber">The phone number.</param>
/// <param name="RoleId">The role to assign.</param>
/// <param name="DedicatedAccess">
/// Accesses granted directly, written as <c>resource:permission,permission</c>; <c>null</c> means none.
/// </param>
public sealed record CreateUserRequest(
    string Login,
    string FullName,
    string? Password,
    string? Email,
    string? PhoneNumber,
    Guid? RoleId,
    IReadOnlyList<string>? DedicatedAccess);

/// <summary>
/// Updates a user's profile.
/// </summary>
public sealed record UpdateUserProfileRequest(string FullName, string? Email, string? PhoneNumber);

/// <summary>
/// Replaces a user's role and dedicated access.
/// </summary>
/// <param name="RoleId">The role to assign; <c>null</c> removes the role.</param>
/// <param name="DedicatedAccess">
/// Accesses granted directly, written as <c>resource:permission,permission</c>; <c>null</c> means none.
/// </param>
public sealed record UpdateUserAccessRequest(Guid? RoleId, IReadOnlyList<string>? DedicatedAccess);

/// <summary>
/// Creates a role.
/// </summary>
/// <param name="Name">The role name.</param>
/// <param name="Accesses">Accesses the role bundles, written as <c>resource:permission,permission</c>.</param>
public sealed record CreateRoleRequest(string Name, IReadOnlyList<string> Accesses);

/// <summary>
/// Renames a role and replaces the accesses it bundles.
/// </summary>
/// <param name="Name">The role name.</param>
/// <param name="Accesses">Accesses the role bundles, written as <c>resource:permission,permission</c>.</param>
public sealed record UpdateRoleRequest(string Name, IReadOnlyList<string> Accesses);
