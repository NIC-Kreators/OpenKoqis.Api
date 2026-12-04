using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Application.Dto;

namespace OpenKoqis.Humans.Infrastructure.Persistence.ReadStores;

/// <summary>
/// <see cref="IRoleReadStore"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class RoleReadStore(HumansDbContext dbContext) : IRoleReadStore
{
    private readonly HumansDbContext _dbContext = dbContext;

    public Task<PaginatedResponseDto<RoleSummaryDto>> GetRoles(RoleFilter filter, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<RoleSummaryDto?> GetRoleById(RoleId id, CancellationToken ct = default)
        => throw new NotImplementedException();
}
