using Microsoft.EntityFrameworkCore;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Domain.Roles;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Repositories;

/// <summary>
/// <see cref="IRoleRepository"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class RoleRepository(HumansDbContext dbContext) : IRoleRepository
{
    private readonly HumansDbContext _dbContext = dbContext;

    public Task<Role?> GetRoleWithId(RoleId id, CancellationToken ct = default)
        => _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == id, ct);

    public void Add(Role role) => _dbContext.Roles.Add(role);

    public void Remove(Role role) => _dbContext.Roles.Remove(role);
}
