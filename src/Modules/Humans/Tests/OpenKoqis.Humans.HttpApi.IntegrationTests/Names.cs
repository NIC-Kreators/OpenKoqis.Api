namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

/// <summary>
/// Values unique across the test session, so tests sharing Keycloak never collide.
/// </summary>
internal static class Names
{
    /// <summary>
    /// A password the test realm's policy accepts.
    /// </summary>
    public const string Password = "Passw0rd-long";

    public static string UniqueLogin() => $"u{Guid.NewGuid():N}"[..21];

    public static string UniqueEmail() => $"{UniqueLogin()}@example.com";

    /// <summary>
    /// A role name of letters only, as the domain requires.
    /// </summary>
    public static string UniqueRoleName()
        => "Role" + new string([.. Enumerable.Range(0, 10).Select(_ => (char)('a' + Random.Shared.Next(26)))]);
}
