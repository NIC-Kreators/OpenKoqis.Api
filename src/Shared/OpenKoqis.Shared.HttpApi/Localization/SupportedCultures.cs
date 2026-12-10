namespace OpenKoqis.Shared.HttpApi.Localization;

/// <summary>
/// Cultures supported by the HTTP API.
/// </summary>
public static class SupportedCultures
{
    public const string Default = "en";

    public static readonly IReadOnlyList<string> All = [Default, "ru", "kk"];
}
