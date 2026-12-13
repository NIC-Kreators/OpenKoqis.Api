using Microsoft.EntityFrameworkCore;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.Persistence.ReadStores;

/// <summary>
/// <see cref="IRoleReadStore"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class RoleReadStore(HumansDbContext dbContext) : IRoleReadStore
{
    private const string AccessesField = "_accesses";

    private readonly HumansDbContext _dbContext = dbContext;

    public async Task<PaginatedResponseDto<RoleSummaryDto>> GetRoles(RoleFilter filter, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
    {
        var roles = _dbContext.Roles.AsNoTracking();

        if (filter.Search is not null)
        {
            var pattern = LikePattern.Contains(filter.Search);
            roles = roles.Where(r => EF.Functions.ILike(r.Name, pattern));
        }

        var total = await roles.CountAsync(ct);
        var pageSize = (int)pageRequest.PageSize;

        var rows = await Summaries(roles)
            .OrderBy(x => x.Name.ToLower())
            .ThenBy(x => x.Id)
            .Skip((int)(pageRequest.Page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PaginatedResponseDto<RoleSummaryDto>(
            [.. rows.Select(ToDto)],
            (uint)((total + pageSize - 1) / pageSize));
    }

    public async Task<RoleSummaryDto?> GetRoleById(RoleId id, CancellationToken ct = default)
    {
        var row = await Summaries(_dbContext.Roles.AsNoTracking().Where(r => r.Id == id)).SingleOrDefaultAsync(ct);

        return row is null ? null : ToDto(row);
    }

    private IQueryable<RoleRow> Summaries(IQueryable<Role> roles) => roles.Select(r => new RoleRow
    {
        Id = r.Id,
        Name = r.Name,
        Accesses = EF.Property<HashSet<Access>>(r, AccessesField),
        CreatedBy = r.CreatedBy,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt,
        UsersCount = _dbContext.Users.Count(u => u.RoleId == r.Id && u.DeletedAt == null),
    });

    private static RoleSummaryDto ToDto(RoleRow row) => new()
    {
        Id = row.Id,
        Name = row.Name,
        Accesses = [.. row.Accesses.Select(a => a.ToString())],
        CreatedBy = row.CreatedBy,
        CreatedAt = row.CreatedAt,
        UpdatedAt = row.UpdatedAt,
        UsersCount = row.UsersCount,
    };

    private sealed class RoleRow
    {
        public required RoleId Id { get; init; }
        public required string Name { get; init; }
        public required HashSet<Access> Accesses { get; init; }
        public required UserId CreatedBy { get; init; }
        public required DateTime CreatedAt { get; init; }
        public required DateTime UpdatedAt { get; init; }
        public required int UsersCount { get; init; }
    }
}
