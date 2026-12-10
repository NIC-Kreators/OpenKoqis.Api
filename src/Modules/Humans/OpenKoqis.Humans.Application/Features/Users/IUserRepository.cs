using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Application.Features.Users;

/// <summary>
/// Persisted users of the Humans module, loaded for use cases that change them. Users returned by this repository
/// are tracked: changes made to them are persisted when <see cref="IHumansUnitOfWork"/> saves changes. Query results
/// come from <see cref="IUserReadStore"/> instead.
/// </summary>
public interface IUserRepository
{
    /// <summary>
    /// Returns the user with the given <paramref name="id"/>; <c>null</c> when there is none or it is soft-deleted.
    /// </summary>
    Task<User?> GetUserWithId(UserId id, CancellationToken ct = default);

    /// <summary>
    /// Returns the user with the given <paramref name="id"/>, soft-deleted or not; <c>null</c> when there is none.
    /// </summary>
    Task<User?> GetUserWithIdIncludingDeleted(UserId id, CancellationToken ct = default);

    /// <summary>
    /// Returns the users assigned to the role <paramref name="roleId"/>, excluding soft-deleted ones.
    /// </summary>
    Task<IReadOnlyList<User>> GetActiveUsersWithRole(RoleId roleId, CancellationToken ct = default);

    /// <summary>
    /// Whether a root user is already persisted.
    /// </summary>
    Task<bool> IsRootAlreadyExists(CancellationToken ct = default);

    /// <summary>
    /// Whether any persisted user, soft-deleted ones included, is linked to the identity <paramref name="identityId"/>.
    /// </summary>
    Task<bool> IsIdentityLinked(string identityId, CancellationToken ct = default);

    /// <summary>
    /// Whether a non-deleted persisted user is linked to the identity <paramref name="identityId"/>.
    /// </summary>
    Task<bool> IsIdentityLinkedToActiveUser(string identityId, CancellationToken ct = default);

    /// <summary>
    /// Returns the subset of <paramref name="identityIds"/> that persisted users, soft-deleted ones included, are linked to.
    /// </summary>
    Task<IReadOnlySet<string>> GetLinkedIdentityIds(IReadOnlyCollection<string> identityIds, CancellationToken ct = default);

    /// <summary>
    /// Starts tracking a new user; it is persisted when <see cref="IHumansUnitOfWork"/> saves changes.
    /// </summary>
    void Add(User user);
}
