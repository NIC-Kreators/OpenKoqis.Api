using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// <see cref="IHumansUnitOfWork"/> over <see cref="HumansDbContext"/>. Unique violations of the module's invariants
/// are reported as errors; every other failure propagates.
/// </summary>
internal sealed class HumansUnitOfWork(HumansDbContext dbContext) : IHumansUnitOfWork
{
    private readonly HumansDbContext _dbContext = dbContext;

    public async Task<ErrorOr<Success>> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await _dbContext.SaveChangesAsync(ct);

            return Result.Success;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        } violation)
        {
            var error = await MapUniqueViolation(violation.ConstraintName, ct);
            if (error is null)
                throw;

            return error.Value;
        }
    }

    private async Task<Error?> MapUniqueViolation(string? constraintName, CancellationToken ct)
    {
        switch (constraintName)
        {
            case HumansConstraints.UsersSingleRoot:
                return UserErrors.RootAlreadyExists;

            case HumansConstraints.UsersIdentityId:
                var identityId = await FindConflictingIdentityId(ct);
                return identityId is null ? null : UserErrors.IdentityAlreadyLinked(identityId);

            case HumansConstraints.RolesNameCaseInsensitive:
                var name = await FindConflictingRoleName(ct);
                return name is null ? null : RoleErrors.NameAlreadyExists(name);

            default:
                return null;
        }
    }

    /// <summary>
    /// Npgsql does not expose which key collided, so the culprit is deduced from the users being added: the one whose
    /// identity is already stored, else the first identity added twice, else the first one added.
    /// </summary>
    private async Task<string?> FindConflictingIdentityId(CancellationToken ct)
    {
        var candidates = _dbContext.ChangeTracker.Entries<User>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity.IdentityId)
            .ToList();

        if (candidates.Count == 0)
            return null;

        var stored = await _dbContext.Users
            .AsNoTracking()
            .Where(u => candidates.Contains(u.IdentityId))
            .Select(u => u.IdentityId)
            .ToListAsync(ct);

        return PickConflicting(candidates, candidates, stored);
    }

    /// <summary>
    /// Npgsql does not expose which key collided, so the culprit is deduced from the roles being added or renamed:
    /// the one whose lowercased name is already held by another stored role, else the first name used twice, else the
    /// first one. Names are compared lowercased, as the unique index does.
    /// </summary>
    private async Task<string?> FindConflictingRoleName(CancellationToken ct)
    {
        var candidates = _dbContext.ChangeTracker.Entries<Role>()
            .Where(e => e.State == EntityState.Added
                || (e.State == EntityState.Modified && e.Property(r => r.Name).IsModified))
            .Select(e => (e.Entity.Id, e.Entity.Name))
            .ToList();

        if (candidates.Count == 0)
            return null;

        var names = candidates.Select(c => c.Name).ToList();
        var lowered = names.Select(n => n.ToLowerInvariant()).ToList();
        var candidateIds = candidates.Select(c => c.Id).ToList();

        var stored = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => !candidateIds.Contains(r.Id) && lowered.Contains(r.Name.ToLower()))
            .Select(r => r.Name)
            .ToListAsync(ct);

        return PickConflicting(names, lowered, stored.Select(n => n.ToLowerInvariant()).ToList());
    }

    /// <summary>
    /// Picks the candidate whose key is already stored; failing that, the first one sharing its key with another
    /// candidate; failing that, the first candidate. <paramref name="keys"/> parallels <paramref name="candidates"/>.
    /// </summary>
    private static string PickConflicting(IReadOnlyList<string> candidates, IReadOnlyList<string> keys, IReadOnlyCollection<string> storedKeys)
    {
        for (var i = 0; i < candidates.Count; i++)
        {
            if (storedKeys.Contains(keys[i]))
                return candidates[i];
        }

        for (var i = 0; i < candidates.Count; i++)
        {
            if (keys.Count(k => k == keys[i]) > 1)
                return candidates[i];
        }

        return candidates[0];
    }
}
