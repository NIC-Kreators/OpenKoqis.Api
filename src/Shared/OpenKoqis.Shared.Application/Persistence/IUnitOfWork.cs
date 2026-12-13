using ErrorOr;

namespace OpenKoqis.Shared.Application.Persistence;

/// <summary>
/// Persists pending changes within a module's persistence boundary as a single atomic unit of work.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Flushes all pending changes to the underlying store.
    /// </summary>
    Task<ErrorOr<Success>> SaveChangesAsync(CancellationToken ct = default);
}
