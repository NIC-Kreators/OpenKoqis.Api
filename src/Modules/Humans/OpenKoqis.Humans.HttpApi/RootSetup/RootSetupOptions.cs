namespace OpenKoqis.Humans.HttpApi.RootSetup;

/// <summary>
/// Settings of the root administrator setup, bound from <see cref="SectionName"/>.
/// </summary>
public sealed class RootSetupOptions
{
    public const string SectionName = "Humans:RootSetup";

    /// <summary>
    /// The setup token to require; when empty a random token is generated at startup.
    /// </summary>
    public string? Token { get; set; }
}
