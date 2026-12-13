using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Authorization;

/// <summary>
/// The <c>user</c> resource: people who can sign in, their profiles, roles and dedicated access.
/// </summary>
public static class UserResource
{
    public const string Name = "user";

    /// <summary>
    /// Lists and views users, including soft-deleted ones.
    /// </summary>
    public const string Read = "read";

    /// <summary>
    /// Creates users.
    /// </summary>
    public const string Create = "create";

    /// <summary>
    /// Edits a user's profile: name, contact details and location.
    /// </summary>
    public const string Edit = "edit";

    /// <summary>
    /// Assigns a user's role and dedicated access.
    /// </summary>
    public const string Grant = "grant";

    /// <summary>
    /// Soft-deletes and restores users.
    /// </summary>
    public const string Delete = "delete";

    public static readonly Resource Definition = new(Name, [Read, Create, Edit, Grant, Delete]);
}

/// <summary>
/// The <c>role</c> resource: named bundles of access that can be assigned to users.
/// </summary>
public static class RoleResource
{
    public const string Name = "role";

    /// <summary>
    /// Lists and views roles.
    /// </summary>
    public const string Read = "read";

    /// <summary>
    /// Creates roles.
    /// </summary>
    public const string Create = "create";

    /// <summary>
    /// Renames roles and changes the access they bundle.
    /// </summary>
    public const string Edit = "edit";

    /// <summary>
    /// Deletes roles.
    /// </summary>
    public const string Delete = "delete";

    public static readonly Resource Definition = new(Name, [Read, Create, Edit, Delete]);
}

/// <summary>
/// The <c>identity</c> resource: accounts held by the identity provider.
/// </summary>
public static class IdentityResource
{
    public const string Name = "identity";

    /// <summary>
    /// Searches identity-provider accounts.
    /// </summary>
    public const string Read = "read";

    public static readonly Resource Definition = new(Name, [Read]);
}
