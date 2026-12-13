using Microsoft.EntityFrameworkCore;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.Persistence.ReadStores;

/// <summary>
/// <see cref="IUserReadStore"/> over <see cref="HumansDbContext"/>.
/// </summary>
/// <remarks>
/// Search runs as parameterized SQL because EF Core cannot pass the value-converted login, email, phone number and
/// name columns to <c>ILIKE</c>. The SQL result is a composable query, so counting, ordering and paging stay in LINQ.
/// </remarks>
internal sealed class UserReadStore(HumansDbContext dbContext) : IUserReadStore
{
    private readonly HumansDbContext _dbContext = dbContext;

    public async Task<PaginatedResponseDto<UserDto>> GetUsers(UserFilter filter, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
    {
        var pattern = filter.Search is null ? null : LikePattern.Contains(filter.Search);
        var roleId = filter.RoleId?.Value;
        var isDeleted = filter.IsDeleted;

        var users = _dbContext.Database.SqlQuery<UserRow>(
            $"""
            SELECT u.id AS id, u.identity_id AS identity_id, u.login AS login, u.email AS email,
                   u.phone_number AS phone_number, u.full_name AS full_name, u.is_root AS is_root,
                   u.role_id AS role_id, r.name AS role_name, u.dedicated_access AS dedicated_access,
                   u.location_id AS location_id, u.created_at AS created_at, u.deleted_at AS deleted_at
            FROM humans.users u
            LEFT JOIN humans.roles r ON r.id = u.role_id
            WHERE (u.deleted_at IS NOT NULL) = {isDeleted}
              AND ({roleId}::uuid IS NULL OR u.role_id = {roleId}::uuid)
              AND ({pattern}::text IS NULL
                   OR u.full_name ILIKE {pattern}::text
                   OR u.login ILIKE {pattern}::text
                   OR u.email ILIKE {pattern}::text
                   OR u.phone_number ILIKE {pattern}::text)
            """);

        var total = await users.CountAsync(ct);
        var pageSize = (int)pageRequest.PageSize;

        var rows = await users
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Skip((int)(pageRequest.Page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PaginatedResponseDto<UserDto>(
            [.. rows.Select(ToDto)],
            (uint)((total + pageSize - 1) / pageSize));
    }

    public async Task<UserDto?> GetUserById(UserId id, CancellationToken ct = default)
    {
        var guid = id.Value;

        var row = await _dbContext.Database.SqlQuery<UserRow>(
            $"""
            SELECT u.id AS id, u.identity_id AS identity_id, u.login AS login, u.email AS email,
                   u.phone_number AS phone_number, u.full_name AS full_name, u.is_root AS is_root,
                   u.role_id AS role_id, r.name AS role_name, u.dedicated_access AS dedicated_access,
                   u.location_id AS location_id, u.created_at AS created_at, u.deleted_at AS deleted_at
            FROM humans.users u
            LEFT JOIN humans.roles r ON r.id = u.role_id
            WHERE u.id = {guid}
            """).SingleOrDefaultAsync(ct);

        return row is null ? null : ToDto(row);
    }

    public async Task<UserDto?> GetActiveUserByIdentityId(string identityId, CancellationToken ct = default)
    {
        var row = await _dbContext.Database.SqlQuery<UserRow>(
            $"""
            SELECT u.id AS id, u.identity_id AS identity_id, u.login AS login, u.email AS email,
                   u.phone_number AS phone_number, u.full_name AS full_name, u.is_root AS is_root,
                   u.role_id AS role_id, r.name AS role_name, u.dedicated_access AS dedicated_access,
                   u.location_id AS location_id, u.created_at AS created_at, u.deleted_at AS deleted_at
            FROM humans.users u
            LEFT JOIN humans.roles r ON r.id = u.role_id
            WHERE u.identity_id = {identityId} AND u.deleted_at IS NULL
            """).SingleOrDefaultAsync(ct);

        return row is null ? null : ToDto(row);
    }

    public Task<bool> IsRootConfigured(CancellationToken ct = default)
        => _dbContext.Users.AsNoTracking().AnyAsync(u => u.IsRoot, ct);

    private static UserDto ToDto(UserRow row) => new()
    {
        Id = new UserId(row.Id),
        IdentityId = row.IdentityId,
        Login = row.Login,
        Email = row.Email,
        PhoneNumber = row.PhoneNumber,
        FullName = row.FullName,
        IsRoot = row.IsRoot,
        RoleId = row.RoleId is { } roleId ? new RoleId(roleId) : null,
        RoleName = row.RoleName,
        DedicatedAccess = row.DedicatedAccess,
        LocationId = row.LocationId is { } locationId ? new LocationId(locationId) : null,
        DeletedAt = row.DeletedAt,
    };

    private sealed class UserRow
    {
        public Guid Id { get; init; }
        public string IdentityId { get; init; } = null!;
        public string Login { get; init; } = null!;
        public string? Email { get; init; }
        public string? PhoneNumber { get; init; }
        public string FullName { get; init; } = null!;
        public bool IsRoot { get; init; }
        public Guid? RoleId { get; init; }
        public string? RoleName { get; init; }
        public string[] DedicatedAccess { get; init; } = null!;
        public Guid? LocationId { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? DeletedAt { get; init; }
    }
}
