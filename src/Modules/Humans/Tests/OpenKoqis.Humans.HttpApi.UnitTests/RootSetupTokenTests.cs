using AwesomeAssertions;
using OpenKoqis.Humans.HttpApi.RootSetup;

namespace OpenKoqis.Humans.HttpApi.UnitTests;

public class RootSetupTokenTests
{
    private static RootSetupToken TokenOf(string? value)
    {
        var token = new RootSetupToken();
        if (value is not null)
        {
            token.Set(value);
        }

        return token;
    }

    [Test]
    public void Matches_Equal_Candidate_ReturnsTrue()
        => TokenOf("secret-token").Matches("secret-token").Should().BeTrue();

    [Test]
    public void Matches_Different_Candidate_ReturnsFalse()
        => TokenOf("secret-token").Matches("secret-tokeX").Should().BeFalse();

    [Test]
    public void Matches_Candidate_OfDifferentLength_ReturnsFalse()
    {
        var token = TokenOf("secret-token");

        token.Matches("secret").Should().BeFalse();
        token.Matches("secret-token-and-more").Should().BeFalse();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public void Matches_MissingCandidate_ReturnsFalse(string? candidate)
        => TokenOf("secret-token").Matches(candidate).Should().BeFalse();

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public void Matches_UnsetToken_ReturnsFalse(string? candidate)
        => TokenOf(null).Matches(candidate).Should().BeFalse();
}
