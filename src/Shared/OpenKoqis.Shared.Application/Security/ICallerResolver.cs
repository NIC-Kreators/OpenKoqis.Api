namespace OpenKoqis.Shared.Application.Security;

/// <summary>
/// Turns the identity an authenticated request carries into the <see cref="Caller"/> behind it.
/// </summary>
public interface ICallerResolver
{
    /// <summary>
    /// Returns the caller linked to the identity provider's <paramref name="identityId"/>, with their current
    /// effective access; <c>null</c> when no active user is linked to it.
    /// </summary>
    Task<Caller?> Resolve(string identityId, CancellationToken ct = default);
}
