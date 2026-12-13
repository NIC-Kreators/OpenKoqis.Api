using ErrorOr;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Dto;

namespace OpenKoqis.Humans.Application.Services;

/// <summary>
/// An account in the external identity provider.
/// </summary>
/// <param name="Id">The provider-side id; stored on the user as <c>IdentityId</c>.</param>
/// <param name="Login">The login the identity signs in with.</param>
/// <param name="IsEnabled">Whether the identity is allowed to sign in.</param>
public sealed record Identity(string Id, Login Login, bool IsEnabled);

/// <summary>
/// Administrative port to the external identity provider: account lifecycle and invites.
/// Never accepts or stores credentials, and knows nothing about roles or access.
/// </summary>
public interface IIdentityProvider
{
    /// <summary>
    /// Finds the identity with the given <paramref name="login"/>; <c>null</c> when there is none.
    /// </summary>
    Task<Identity?> FindByLogin(Login login, CancellationToken ct = default);

    /// <summary>
    /// Finds the identity with the given provider-side <paramref name="identityId"/>; <c>null</c> when there is none.
    /// </summary>
    Task<Identity?> FindById(string identityId, CancellationToken ct = default);

    /// <summary>
    /// Returns a page of the identities whose login matches <paramref name="term"/>.
    /// </summary>
    Task<PaginatedResponseDto<Identity>> SearchByLogin(string term, PaginatedRequestDto pageRequest = default, CancellationToken ct = default);

    /// <summary>
    /// Creates an enabled identity without credentials for the given <paramref name="login"/> and optional
    /// <paramref name="email"/>. Fails with <see cref="IdentityErrors.AlreadyExists"/> when the login is taken,
    /// and with validation errors when the login violates the provider's rules.
    /// </summary>
    Task<ErrorOr<Identity>> Create(Login login, Email? email = null, CancellationToken ct = default);

    /// <summary>
    /// Issues a one-time invite (recovery code and flow) for <paramref name="identityId"/> so the person can
    /// set up their own sign-in credential. Fails with <see cref="IdentityErrors.NotFoundById"/> when there is no
    /// such identity.
    /// </summary>
    Task<ErrorOr<InviteDto>> CreateInvite(string identityId, CancellationToken ct = default);

    /// <summary>
    /// Allows or forbids the identity <paramref name="identityId"/> to sign in. Disabling also ends its active
    /// sessions. Fails with <see cref="IdentityErrors.NotFoundById"/> when there is no such identity.
    /// </summary>
    Task<ErrorOr<Success>> SetEnabled(string identityId, bool isEnabled, CancellationToken ct = default);

    /// <summary>
    /// Deletes the identity <paramref name="identityId"/> from the provider. Deleting an identity that no longer
    /// exists succeeds, so compensating calls can be retried.
    /// </summary>
    Task<ErrorOr<Deleted>> Delete(string identityId, CancellationToken ct = default);
}
