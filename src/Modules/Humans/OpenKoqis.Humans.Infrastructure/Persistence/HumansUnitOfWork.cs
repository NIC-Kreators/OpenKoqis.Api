using ErrorOr;
using OpenKoqis.Humans.Application.Persistence;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// <see cref="IHumansUnitOfWork"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class HumansUnitOfWork(HumansDbContext dbContext) : IHumansUnitOfWork
{
    private readonly HumansDbContext _dbContext = dbContext;

    public Task<ErrorOr<Success>> SaveChangesAsync(CancellationToken ct = default)
        => throw new NotImplementedException();
}
