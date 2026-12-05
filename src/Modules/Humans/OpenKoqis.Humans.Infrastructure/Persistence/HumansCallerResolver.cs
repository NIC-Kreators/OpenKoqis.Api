using Microsoft.EntityFrameworkCore;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// <see cref="ICallerResolver"/> over <see cref="HumansDbContext"/>. Reads without change tracking, with one query for
/// the user and at most one more for their role.
/// </summary>
internal sealed class HumansCallerResolver(HumansDbContext dbContext) : ICallerResolver
{
    private readonly HumansDbContext _dbContext = dbContext;

    public async Task<Caller?> Resolve(string identityId, CancellationToken ct = default)
    {
        var user = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.IdentityId == identityId && u.DeletedAt == null, ct);

        if (user is null)
            return null;

        if (user.IsRoot)
            return new Caller(user.Id, IsRoot: true, new HashSet<Access>());

        var role = user.RoleId is { } roleId
            ? await _dbContext.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId, ct)
            : null;

        var access = role is null
            ? Access.Merge(user.DedicatedAccess)
            : user.ResolveFullAccess(role).Value;

        return new Caller(user.Id, IsRoot: false, access);
    }
}
