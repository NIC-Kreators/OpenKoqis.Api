using System.Diagnostics;
using ErrorOr;
using OpenKoqis.Humans.Domain.Users.Errors;

namespace OpenKoqis.Humans.Domain.Users.Types;

/// <summary>
/// A name the user signs in with: 3 to 64 lowercase latin letters, digits, '.', '_' and '-', starting with a letter
/// and ending with a letter or digit. It covers names chosen in OpenKoqis and names coming from LDAP or other
/// applications, such as <c>john.doe</c>.
/// </summary>
[DebuggerDisplay("{Value}")]
public sealed class Username : Login
{
    public const int MinLength = 3;
    public const int MaxLength = 64;

    private Username() { }

    /// <summary>
    /// Trims and lowercases <paramref name="raw"/> and validates it as a username.
    /// </summary>
    public static new ErrorOr<Username> Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return LoginErrors.Empty;

        var normalized = raw.Trim().ToLowerInvariant();

        if (!IsValid(normalized))
            return LoginErrors.InvalidUsername;

        return new Username { Value = normalized };
    }

    private static bool IsValid(ReadOnlySpan<char> name)
    {
        if (name.Length is < MinLength or > MaxLength)
            return false;

        if (!char.IsAsciiLetterLower(name[0]) || !(char.IsAsciiLetterLower(name[^1]) || char.IsAsciiDigit(name[^1])))
            return false;

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('.' or '_' or '-'))
                return false;
        }

        return true;
    }
}
