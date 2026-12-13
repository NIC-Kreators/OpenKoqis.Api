using Microsoft.EntityFrameworkCore;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Repositories;

/// <summary>
/// <see cref="IUserRepository"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class UserRepository(HumansDbContext dbContext) : IUserRepository
{
    private readonly HumansDbContext _dbContext = dbContext;

    public Task<User?> GetUserWithId(UserId id, CancellationToken ct = default)
        => _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id && u.DeletedAt == null, ct);

    public Task<User?> GetUserWithIdIncludingDeleted(UserId id, CancellationToken ct = default)
        => _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> GetActiveUsersWithRole(RoleId roleId, CancellationToken ct = default)
        => await _dbContext.Users.Where(u => u.RoleId == roleId && u.DeletedAt == null).ToListAsync(ct);

    public Task<bool> IsRootAlreadyExists(CancellationToken ct = default)
        => _dbContext.Users.AnyAsync(u => u.IsRoot, ct);

    public Task<bool> IsIdentityLinked(string identityId, CancellationToken ct = default)
        => _dbContext.Users.AnyAsync(u => u.IdentityId == identityId, ct);

    public Task<bool> IsIdentityLinkedToActiveUser(string identityId, CancellationToken ct = default)
        => _dbContext.Users.AnyAsync(u => u.IdentityId == identityId && u.DeletedAt == null, ct);

    public async Task<IReadOnlySet<string>> GetLinkedIdentityIds(IReadOnlyCollection<string> identityIds, CancellationToken ct = default)
    {
        if (identityIds.Count == 0)
            return new HashSet<string>();

        var ids = identityIds.ToArray();

        return await _dbContext.Users
            .Where(u => ids.Contains(u.IdentityId))
            .Select(u => u.IdentityId)
            .ToHashSetAsync(ct);
    }

    public void Add(User user) => _dbContext.Users.Add(user);
}
