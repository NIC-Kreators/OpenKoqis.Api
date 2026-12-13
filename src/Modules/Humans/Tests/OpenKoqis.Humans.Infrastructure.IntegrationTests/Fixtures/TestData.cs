using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Builders for valid domain objects and values unique across the test session, so tests sharing Keycloak and Garnet
/// never collide and only spell out what they are about.
/// </summary>
internal static class TestData
{
    /// <summary>
    /// A password the test realm's policy accepts.
    /// </summary>
    public const string Password = "Passw0rd-long";

    public static string UniqueSuffix() => Guid.NewGuid().ToString("N")[..20];

    public static string UniqueUsername() => $"u{UniqueSuffix()}";

    public static string UniqueEmail() => $"u{UniqueSuffix()}@example.com";

    public static string UniquePhoneNumber() => $"+7{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}";

    /// <summary>
    /// A role name of letters only, as <c>NameRules</c> requires, unique in the session.
    /// </summary>
    public static string UniqueRoleName()
        => "Role" + new string([.. Enumerable.Range(0, 10).Select(_ => (char)('a' + Random.Shared.Next(26)))]);

    public static Access AccessOf(string raw) => Access.Parse(raw).Value;

    public static Access[] AccessesOf(params string[] raw) => [.. raw.Select(AccessOf)];

    public static HumanName HumanNameOf(string raw = "Ivan Ivanov") => HumanName.Parse(raw).Value;

    public static Login LoginOf(string raw) => Login.Parse(raw).Value;

    /// <summary>
    /// A role with a unique name and the <c>bin:read</c> access unless other accesses are given.
    /// </summary>
    public static Role NewRole(string? name = null, UserId? createdBy = null, params string[] accesses)
        => Role.Create(new Role.CreationAttributes
        {
            Name = name ?? UniqueRoleName(),
            Accesses = AccessesOf(accesses.Length > 0 ? accesses : ["bin:read"]),
            CreatedBy = createdBy ?? UserId.New(),
        }).Value;

    /// <summary>
    /// A regular user with a unique username login and identity id, and the <c>bin:read</c> dedicated access unless
    /// other accesses are given.
    /// </summary>
    public static User NewUser(
        Login? login = null,
        string? identityId = null,
        RoleId? roleId = null,
        HumanName? name = null,
        Email? email = null,
        PhoneNumber? phoneNumber = null,
        params string[] dedicatedAccess)
        => User.Create(new User.CreationAttributes
        {
            Login = login ?? LoginOf(UniqueUsername()),
            IdentityId = identityId ?? $"identity-{Guid.NewGuid()}",
            Name = name ?? HumanNameOf(),
            RoleId = roleId,
            Email = email,
            PhoneNumber = phoneNumber,
            DedicatedAccess = AccessesOf(dedicatedAccess.Length > 0 ? dedicatedAccess : ["bin:read"]),
        }).Value;

    public static User NewRoot(Login? login = null, string? identityId = null)
        => User.CreateRoot(
            login ?? LoginOf(UniqueUsername()),
            identityId ?? $"identity-{Guid.NewGuid()}",
            HumanNameOf("Root")).Value;
}
