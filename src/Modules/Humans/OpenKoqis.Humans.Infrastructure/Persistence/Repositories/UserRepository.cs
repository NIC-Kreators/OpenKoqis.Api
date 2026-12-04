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
        => throw new NotImplementedException();

    public Task<User?> GetUserWithIdIncludingDeleted(UserId id, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<IReadOnlyList<User>> GetActiveUsersWithRole(RoleId roleId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<bool> IsRootAlreadyExists(CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<bool> IsIdentityLinked(string identityId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<IReadOnlySet<string>> GetLinkedIdentityIds(IReadOnlyCollection<string> identityIds, CancellationToken ct = default)
        => throw new NotImplementedException();

    public void Add(User user)
        => throw new NotImplementedException();
}
