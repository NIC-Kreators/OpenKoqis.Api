using AwesomeAssertions;
using OpenKoqis.Humans.Application.Authorization;

namespace OpenKoqis.Humans.Application.UnitTests.Authorization;

public class HumansResourceCatalogTests
{
    /// <summary>
    /// The catalog holds exactly the user, role and identity resources.
    /// </summary>
    [Test]
    public void All_ContainsExactlyUserRoleAndIdentityResources()
    {
        // Arrange
        var catalog = new HumansResourceCatalog();

        // Act
        var names = catalog.All.Select(r => r.Name);

        // Assert
        names.Should().BeEquivalentTo(["user", "role", "identity"]);
    }

    /// <summary>
    /// The user resource allows read, create, edit, grant and delete.
    /// </summary>
    [Test]
    public void All_UserResource_AllowsReadCreateEditGrantDelete()
    {
        // Arrange
        var catalog = new HumansResourceCatalog();

        // Act
        var user = catalog.All.Single(r => r.Name == UserResource.Name);

        // Assert
        user.AllowedPermissions.Should().BeEquivalentTo(["read", "create", "edit", "grant", "delete"]);
    }

    /// <summary>
    /// The role resource allows read, create, edit and delete.
    /// </summary>
    [Test]
    public void All_RoleResource_AllowsReadCreateEditDelete()
    {
        // Arrange
        var catalog = new HumansResourceCatalog();

        // Act
        var role = catalog.All.Single(r => r.Name == RoleResource.Name);

        // Assert
        role.AllowedPermissions.Should().BeEquivalentTo(["read", "create", "edit", "delete"]);
    }

    /// <summary>
    /// The identity resource allows only read.
    /// </summary>
    [Test]
    public void All_IdentityResource_AllowsOnlyRead()
    {
        // Arrange
        var catalog = new HumansResourceCatalog();

        // Act
        var identity = catalog.All.Single(r => r.Name == IdentityResource.Name);

        // Assert
        identity.AllowedPermissions.Should().BeEquivalentTo(["read"]);
    }
}
