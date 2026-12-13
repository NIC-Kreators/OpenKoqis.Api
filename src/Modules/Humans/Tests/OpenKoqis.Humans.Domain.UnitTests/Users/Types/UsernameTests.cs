using AwesomeAssertions;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Domain.UnitTests.Users.Types;

public class UsernameTests
{
    /// <summary>
    /// A valid username is stored trimmed and lowercased; dots, underscores and hyphens are allowed inside it, as in
    /// usernames that come from LDAP or other applications.
    /// </summary>
    [Test]
    [Arguments("ivan", "ivan")]
    [Arguments("  ivan-ivanov2  ", "ivan-ivanov2")]
    [Arguments("john.doe", "john.doe")]
    [Arguments("john_doe", "john_doe")]
    [Arguments("j.r.r_tolkien-3", "j.r.r_tolkien-3")]
    [Arguments("ivan--ivanov", "ivan--ivanov")]
    [Arguments("Ivan", "ivan")]
    [Arguments(" John.Doe ", "john.doe")]
    public void Parse_ValidUsername_StoresTrimmedLowercasedValue(string raw, string expected)
    {
        // Act
        var result = Username.Parse(raw);

        // Assert
        result.Value.Value.Should().Be(expected);
    }

    /// <summary>
    /// Usernames of exactly 3 and 64 characters, the minimum and the maximum, are accepted.
    /// </summary>
    [Test]
    [Arguments(3)]
    [Arguments(64)]
    public void Parse_UsernameOfBoundaryLength_Succeeds(int length)
    {
        // Arrange
        var raw = new string('a', length);

        // Act
        var result = Username.Parse(raw);

        // Assert
        result.Value.Value.Should().Be(raw);
    }

    /// <summary>
    /// <see langword="null"/>, empty or whitespace-only input returns <see cref="LoginErrors.Empty"/>.
    /// </summary>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public void Parse_NullOrWhiteSpace_ReturnsEmpty(string? raw)
    {
        // Act
        var result = Username.Parse(raw);

        // Assert
        result.FirstError.Should().Be(LoginErrors.Empty);
    }

    /// <summary>
    /// Input that is shorter than 3 or longer than 64 characters, contains anything but latin letters, digits, '.',
    /// '_' and '-', does not start with a letter, or does not end with a letter or digit returns
    /// <see cref="LoginErrors.InvalidUsername"/>.
    /// </summary>
    [Test]
    [Arguments("a")]
    [Arguments("ab")]
    [Arguments("1ivan")]
    [Arguments("87011234567")]
    [Arguments(".ivan")]
    [Arguments("_ivan")]
    [Arguments("-ivan")]
    [Arguments("ivan.")]
    [Arguments("ivan_")]
    [Arguments("ivan-")]
    [Arguments("ivan*")]
    [Arguments("ivan ivanov")]
    [Arguments("ivan@example")]
    [Arguments("ivan+1")]
    [Arguments("иван")]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Parse_InvalidUsername_ReturnsInvalidUsername(string raw)
    {
        // Act
        var result = Username.Parse(raw);

        // Assert
        result.FirstError.Should().Be(LoginErrors.InvalidUsername);
    }
}
