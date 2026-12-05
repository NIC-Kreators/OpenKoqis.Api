using System.Security.Cryptography;
using System.Text;

namespace OpenKoqis.Humans.HttpApi.RootSetup;

/// <summary>
/// Holds the token that authorizes creating the root administrator.
/// </summary>
internal sealed class RootSetupToken
{
    /// <summary>
    /// The current token; <c>null</c> until it is set at startup.
    /// </summary>
    public string? Value { get; private set; }

    public void Set(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        Value = token;
    }

    /// <summary>
    /// Compares <paramref name="candidate"/> to the current token in constant time. Returns <c>false</c> when either
    /// is missing or empty.
    /// </summary>
    public bool Matches(string? candidate)
    {
        var current = Value;
        if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(current),
            Encoding.UTF8.GetBytes(candidate));
    }
}
