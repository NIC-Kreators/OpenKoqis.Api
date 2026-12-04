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
        => throw new NotImplementedException();

    public void Add(Role role)
        => throw new NotImplementedException();

    public void Remove(Role role)
        => throw new NotImplementedException();
}
