using AwesomeAssertions;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.HttpApi.UnitTests;

public class ResponseMappingTests
{
    [Test]
    public void UserResponse_From_CopiesEveryField()
    {
        var id = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var locationId = Guid.NewGuid();
        var deletedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var dto = new UserDto
        {
            Id = new UserId(id),
            IdentityId = "idp-1",
            Login = "jane",
            Email = "jane@example.com",
            PhoneNumber = "+77001234567",
            FullName = "Jane Doe",
            IsRoot = true,
            RoleId = new RoleId(roleId),
            RoleName = "Manager",
            DedicatedAccess = ["user:read"],
            LocationId = new LocationId(locationId),
            DeletedAt = deletedAt,
        };

        var response = UserResponse.From(dto);

        response.Should().BeEquivalentTo(new UserResponse(
            id,
            "idp-1",
            "jane",
            "jane@example.com",
            "+77001234567",
            "Jane Doe",
            true,
            roleId,
            "Manager",
            ["user:read"],
            locationId,
            deletedAt));
    }

    [Test]
    public void UserResponse_From_KeepsMissingOptionalIdsNull()
    {
        var dto = new UserDto
        {
            Id = UserId.New(),
            IdentityId = "idp-2",
            Login = "bob",
            FullName = "Bob",
            IsRoot = false,
            DedicatedAccess = [],
        };

        var response = UserResponse.From(dto);

        response.RoleId.Should().BeNull();
        response.LocationId.Should().BeNull();
        response.DeletedAt.Should().BeNull();
    }

    [Test]
    public void RoleSummaryResponse_From_CopiesEveryField()
    {
        var id = Guid.NewGuid();
        var createdBy = Guid.NewGuid();
        var createdAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var updatedAt = createdAt.AddDays(1);
        var dto = new RoleSummaryDto
        {
            Id = new RoleId(id),
            Name = "Manager",
            Accesses = ["user:read,edit"],
            CreatedBy = new UserId(createdBy),
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            UsersCount = 3,
        };

        var response = RoleSummaryResponse.From(dto);

        response.Should().BeEquivalentTo(new RoleSummaryResponse(id, "Manager", ["user:read,edit"], createdBy, createdAt, updatedAt, 3));
    }

    [Test]
    public void ResourceResponse_From_OrdersPermissionsOrdinally()
    {
        var response = ResourceResponse.From(new Resource("thing", ["write", "read", "delete"]));

        response.Name.Should().Be("thing");
        response.Permissions.Should().Equal("delete", "read", "write");
    }

    [Test]
    public void RootSetupStatusResponse_From_CopiesIsRootConfigured()
    {
        RootSetupStatusResponse.From(new RootSetupStatusDto(false)).IsRootConfigured.Should().BeFalse();
        RootSetupStatusResponse.From(new RootSetupStatusDto(true)).IsRootConfigured.Should().BeTrue();
    }
}
