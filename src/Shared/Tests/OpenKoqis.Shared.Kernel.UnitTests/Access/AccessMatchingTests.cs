using AwesomeAssertions;
using OpenKoqis.Shared.Kernel.Access;
using KernelAccess = OpenKoqis.Shared.Kernel.Access.Access;

namespace OpenKoqis.Shared.Kernel.UnitTests.Access;

public class AccessMatchingTests
{
    private static KernelAccess Create(string raw) => KernelAccess.Parse(raw).Value;

    private static KernelAccess[] CreateAll(params string[] raw) => raw.Select(Create).ToArray();

    /// <summary>
    /// Without wildcards the resource and the permission must both match exactly.
    /// </summary>
    [Test]
    [Arguments("bin:read", "bin", "read", true)]
    [Arguments("bin:read", "bins", "read", false)]
    [Arguments("bin:read", "bin", "write", false)]
    [Arguments("bin:read,write", "bin", "write", true)]
    [Arguments("bin:read", "bi", "read", false)]
    public void Allows_ExactNames_MatchesOnlyIdenticalNames(string held, string resource, string permission, bool expected)
    {
        // Arrange
        var access = Create(held);

        // Act
        var result = access.Allows(resource, permission);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// <c>*:*</c> allows any permission on any resource.
    /// </summary>
    [Test]
    [Arguments("bin", "read")]
    [Arguments("user-group", "write")]
    [Arguments("x", "y")]
    public void Allows_FullWildcard_AllowsEverything(string resource, string permission)
    {
        // Arrange
        var access = Create("*:*");

        // Act
        var result = access.Allows(resource, permission);

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// <c>*:read</c> allows read on any resource but nothing else.
    /// </summary>
    [Test]
    public void Allows_WildcardResource_AllowsOnlyListedPermission()
    {
        // Arrange
        var access = Create("*:read");

        // Act
        var read = access.Allows("bin", "read");
        var write = access.Allows("bin", "write");

        // Assert
        read.Should().BeTrue();
        write.Should().BeFalse();
    }

    /// <summary>
    /// A trailing <c>*</c> matches the empty run and any suffix, but not a differing prefix.
    /// </summary>
    [Test]
    [Arguments("bin", true)]
    [Arguments("bin-group", true)]
    [Arguments("xbin", false)]
    [Arguments("bi", false)]
    public void Allows_TrailingWildcard_MatchesPrefix(string resource, bool expected)
    {
        // Arrange
        var access = Create("bin*:read");

        // Act
        var result = access.Allows(resource, "read");

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// A leading <c>*</c> matches any prefix.
    /// </summary>
    [Test]
    [Arguments("bin-group", true)]
    [Arguments("-group", true)]
    [Arguments("bin-groups", false)]
    [Arguments("group", false)]
    public void Allows_LeadingWildcard_MatchesSuffix(string resource, bool expected)
    {
        // Arrange
        var access = Create("*-group:read");

        // Act
        var result = access.Allows(resource, "read");

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// A <c>*</c> in the middle matches any run between the fixed ends, including the empty one.
    /// </summary>
    [Test]
    [Arguments("bin", true)]
    [Arguments("bn", true)]
    [Arguments("bins", false)]
    [Arguments("n", false)]
    public void Allows_MiddleWildcard_MatchesBetweenFixedEnds(string resource, bool expected)
    {
        // Arrange
        var access = Create("b*n:read");

        // Act
        var result = access.Allows(resource, "read");

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// Several wildcards need backtracking to the last <c>*</c> to find a match.
    /// </summary>
    [Test]
    [Arguments("xaxab", true)]
    [Arguments("ab", true)]
    [Arguments("xaxbx", false)]
    [Arguments("xabx", false)]
    [Arguments("xbxa", false)]
    public void Allows_SeveralWildcards_BacktracksToFindMatch(string resource, bool expected)
    {
        // Arrange
        var access = Create("*a*b:read");

        // Act
        var result = access.Allows(resource, "read");

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// Wildcards in permissions match the same way as in resources.
    /// </summary>
    [Test]
    [Arguments("read-all", true)]
    [Arguments("read", true)]
    [Arguments("write", false)]
    public void Allows_WildcardPermission_MatchesPermissionGlob(string permission, bool expected)
    {
        // Arrange
        var access = Create("bin:read*");

        // Act
        var result = access.Allows("bin", permission);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// The resource and permission arguments are lowercased and trimmed before matching.
    /// </summary>
    [Test]
    public void Allows_MixedCaseAndWhitespaceInput_IsNormalized()
    {
        // Arrange
        var access = Create("bin:read");

        // Act
        var result = access.Allows(" BIN ", "READ");

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// A null or blank resource or permission is rejected.
    /// </summary>
    [Test]
    public void Allows_BlankArguments_Throws()
    {
        // Arrange
        var access = Create("bin:read");

        // Act
        var nullResource = () => access.Allows(null!, "read");
        var blankPermission = () => access.Allows("bin", " ");

        // Assert
        nullResource.Should().Throw<ArgumentNullException>();
        blankPermission.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// A set allows a request when any of its accesses allows it.
    /// </summary>
    [Test]
    [Arguments("bin", "read", true)]
    [Arguments("user", "write", true)]
    [Arguments("bin", "write", false)]
    [Arguments("alert", "read", false)]
    public void SetAllows_SeveralAccesses_AllowsWhenAnyMatches(string resource, string permission, bool expected)
    {
        // Arrange
        var accesses = CreateAll("bin:read", "user:write");

        // Act
        var result = accesses.Allows(resource, permission);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// An empty set allows nothing.
    /// </summary>
    [Test]
    public void SetAllows_EmptySet_ReturnsFalse()
    {
        // Arrange
        var accesses = Array.Empty<KernelAccess>();

        // Act
        var result = accesses.Allows("bin", "read");

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// A null set is rejected.
    /// </summary>
    [Test]
    public void SetAllows_NullSet_Throws()
    {
        // Arrange
        IEnumerable<KernelAccess> accesses = null!;

        // Act
        var act = () => accesses.Allows("bin", "read");

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// Covers decides whether the held accesses fully include the granted one.
    /// </summary>
    [Test]
    [Arguments("bin:read", "bin:read", true)]
    [Arguments("bin:read,write", "bin:read", true)]
    [Arguments("bin:read", "bin:read,write", false)]
    [Arguments("*:*", "bin*:read", true)]
    [Arguments("*:*", "*:*", true)]
    [Arguments("bin*:read", "bin-*:read", true)]
    [Arguments("bin-*:read", "bin*:read", false)]
    [Arguments("*b:read", "*:read", false)]
    [Arguments("*:read", "*:read", true)]
    [Arguments("bin:read", "user:read", false)]
    public void Covers_SingleHeldAccess_FollowsGlobSemantics(string held, string granted, bool expected)
    {
        // Arrange
        var holder = CreateAll(held);
        var access = Create(granted);

        // Act
        var result = holder.Covers(access);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// The permissions of one granted access may be split across several held accesses.
    /// </summary>
    [Test]
    public void Covers_PermissionsSplitAcrossHeldAccesses_ReturnsTrue()
    {
        // Arrange
        var holder = CreateAll("bin:read", "bin:write");
        var granted = Create("bin:read,write");

        // Act
        var result = holder.Covers(granted);

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// A single permission that no held access allows leaves the granted access uncovered.
    /// </summary>
    [Test]
    public void Covers_OnePermissionMissing_ReturnsFalse()
    {
        // Arrange
        var holder = CreateAll("bin:read", "user:write");
        var granted = Create("bin:read,write");

        // Act
        var result = holder.Covers(granted);

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// A list of granted accesses is covered only when each of them is.
    /// </summary>
    [Test]
    public void Covers_SeveralGranted_RequiresAllCovered()
    {
        // Arrange
        var holder = CreateAll("bin*:read", "user:write");

        // Act
        var covered = holder.Covers(CreateAll("bin-group:read", "user:write"));
        var notCovered = holder.Covers(CreateAll("bin-group:read", "user:read"));

        // Assert
        covered.Should().BeTrue();
        notCovered.Should().BeFalse();
    }

    /// <summary>
    /// Granting nothing is always covered, even by an empty holder.
    /// </summary>
    [Test]
    public void Covers_EmptyGranted_ReturnsTrue()
    {
        // Arrange
        var holder = Array.Empty<KernelAccess>();

        // Act
        var result = holder.Covers(Array.Empty<KernelAccess>());

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// A null holder or granted argument is rejected.
    /// </summary>
    [Test]
    public void Covers_NullArguments_Throws()
    {
        // Arrange
        IEnumerable<KernelAccess> holder = CreateAll("bin:read");

        // Act
        var nullGranted = () => holder.Covers((IEnumerable<KernelAccess>)null!);
        var nullAccess = () => holder.Covers((KernelAccess)null!);
        var nullHolder = () => ((IEnumerable<KernelAccess>)null!).Covers(Create("bin:read"));

        // Assert
        nullGranted.Should().Throw<ArgumentNullException>();
        nullAccess.Should().Throw<ArgumentNullException>();
        nullHolder.Should().Throw<ArgumentNullException>();
    }
}
