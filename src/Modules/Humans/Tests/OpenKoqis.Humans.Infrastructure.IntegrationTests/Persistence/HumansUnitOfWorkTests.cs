using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class HumansUnitOfWorkTests : HumansIntegrationTest
{
    private static async Task<ErrorOr.ErrorOr<ErrorOr.Success>> SaveUserAsync(HumansTestHost host, User user)
    {
        await using var scope = host.NewScope();
        scope.ServiceProvider.GetRequiredService<IUserRepository>().Add(user);
        return await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<ErrorOr.ErrorOr<ErrorOr.Success>> SaveRoleAsync(HumansTestHost host, Role role)
    {
        await using var scope = host.NewScope();
        scope.ServiceProvider.GetRequiredService<IRoleRepository>().Add(role);
        return await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();
    }

    /// <summary>
    /// Saving with nothing tracked succeeds.
    /// </summary>
    [Test]
    public async Task SaveChanges_NothingToSave_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Saving a valid new user and a valid new role succeeds.
    /// </summary>
    [Test]
    public async Task SaveChanges_ValidUserAndRole_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        scope.ServiceProvider.GetRequiredService<IRoleRepository>().Add(NewRole());
        scope.ServiceProvider.GetRequiredService<IUserRepository>().Add(NewUser());

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Saving a second root user in a later unit of work fails with RootAlreadyExists, and the first root stays the
    /// only one.
    /// </summary>
    [Test]
    public async Task SaveChanges_SecondRoot_ReturnsRootAlreadyExists()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var first = NewRoot();
        (await SaveUserAsync(host, first)).IsError.Should().BeFalse();

        // Act
        var result = await SaveUserAsync(host, NewRoot());

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.RootAlreadyExists.Code);

        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        (await repository.IsRootAlreadyExists()).Should().BeTrue();
        (await repository.GetUserWithId(first.Id)).Should().NotBeNull();
    }

    /// <summary>
    /// Saving a user linked to the identity of an existing active user fails with IdentityAlreadyLinked naming the
    /// identity.
    /// </summary>
    [Test]
    public async Task SaveChanges_IdentityOfActiveUser_ReturnsIdentityAlreadyLinked()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var identityId = $"identity-{Guid.NewGuid()}";
        (await SaveUserAsync(host, NewUser(identityId: identityId))).IsError.Should().BeFalse();

        // Act
        var result = await SaveUserAsync(host, NewUser(identityId: identityId));

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.IdentityAlreadyLinked(identityId).Code);
        result.FirstError.Metadata![UserErrors.IdentityIdMetadataKey].Should().Be(identityId);
    }

    /// <summary>
    /// Saving a user linked to the identity of a soft-deleted user fails with IdentityAlreadyLinked naming the
    /// identity.
    /// </summary>
    [Test]
    public async Task SaveChanges_IdentityOfSoftDeletedUser_ReturnsIdentityAlreadyLinked()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var identityId = $"identity-{Guid.NewGuid()}";
        var existing = NewUser(identityId: identityId);
        existing.Delete().IsError.Should().BeFalse();
        (await SaveUserAsync(host, existing)).IsError.Should().BeFalse();

        // Act
        var result = await SaveUserAsync(host, NewUser(identityId: identityId));

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(UserErrors.IdentityAlreadyLinked(identityId).Code);
        result.FirstError.Metadata![UserErrors.IdentityIdMetadataKey].Should().Be(identityId);
    }

    /// <summary>
    /// Saving a role whose name differs from an existing role's only by case fails with NameAlreadyExists naming the
    /// role being saved.
    /// </summary>
    [Test]
    public async Task SaveChanges_RoleNameDifferingByCase_ReturnsNameAlreadyExists()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        (await SaveRoleAsync(host, NewRole("Operators"))).IsError.Should().BeFalse();

        // Act
        var result = await SaveRoleAsync(host, NewRole("operators"));

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(RoleErrors.NameAlreadyExists("operators").Code);
        result.FirstError.Metadata![RoleErrors.NameMetadataKey].Should().Be("operators");
    }

    /// <summary>
    /// Renaming a role to another role's name with different casing fails with NameAlreadyExists naming the new name.
    /// </summary>
    [Test]
    public async Task SaveChanges_RenameToExistingNameWithDifferentCase_ReturnsNameAlreadyExists()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var first = NewRole("Managers");
        var second = NewRole();
        (await SaveRoleAsync(host, first)).IsError.Should().BeFalse();
        (await SaveRoleAsync(host, second)).IsError.Should().BeFalse();

        // Act
        await using var scope = host.NewScope();
        var tracked = await scope.ServiceProvider.GetRequiredService<IRoleRepository>().GetRoleWithId(second.Id);
        tracked.Should().NotBeNull();
        tracked!.Rename("MANAGERS").IsError.Should().BeFalse();
        var result = await scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>().SaveChangesAsync();

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(RoleErrors.NameAlreadyExists("MANAGERS").Code);
        result.FirstError.Metadata![RoleErrors.NameMetadataKey].Should().Be("MANAGERS");
    }

    /// <summary>
    /// Two roles with different names save fine.
    /// </summary>
    [Test]
    public async Task SaveChanges_RolesWithDifferentNames_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        (await SaveRoleAsync(host, NewRole("Operators"))).IsError.Should().BeFalse();

        // Act
        var result = await SaveRoleAsync(host, NewRole("Managers"));

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Saving a user whose role id points to no role throws a DbUpdateException, because only unique violations are
    /// mapped to errors.
    /// </summary>
    [Test]
    public async Task SaveChanges_UserWithUnknownRole_ThrowsDbUpdateException()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        scope.ServiceProvider.GetRequiredService<IUserRepository>().Add(NewUser(roleId: RoleId.New()));
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IHumansUnitOfWork>();

        // Act
        var act = async () => await unitOfWork.SaveChangesAsync();

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
