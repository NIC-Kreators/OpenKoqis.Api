namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Names of the database constraints the Humans module relies on to enforce its invariants.
/// </summary>
internal static class HumansConstraints
{
    public const string UsersIdentityId = "ux_users_identity_id";
    public const string UsersSingleRoot = "ux_users_single_root";
    public const string RolesNameCaseInsensitive = "ux_roles_name_ci";
    public const string UsersRoleId = "fk_users_roles_role_id";
}
