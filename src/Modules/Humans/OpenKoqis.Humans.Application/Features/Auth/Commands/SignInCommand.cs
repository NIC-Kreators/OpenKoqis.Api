using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class SignInCommandRequest : ICommand<ErrorOr<TokensDto>>
{
    public required string Login { get; init; }

    public required string Password { get; init; }
}

/// <summary>
/// Signs a user in and returns tokens from the identity provider. Only an identity linked to an active user gets
/// tokens: an account nobody in OpenKoqis owns, or whose user is soft-deleted, is refused before any password check.
/// Every failure, whether a malformed login, a blank password, an unknown login, an unlinked identity or wrong
/// credentials, is <see cref="IdentityErrors.InvalidCredentials"/>, so sign-in never reveals which part was wrong or
/// whether an account exists.
/// </summary>
public class SignInCommandHandler(
    IIdentityProvider identityProvider,
    IUserRepository userRepository) : ICommandHandler<SignInCommandRequest, ErrorOr<TokensDto>>
{
    public async ValueTask<ErrorOr<TokensDto>> Handle(SignInCommandRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            return IdentityErrors.InvalidCredentials;

        var parsed = Login.Parse(request.Login);

        if (parsed.IsError)
            return IdentityErrors.InvalidCredentials;

        var login = parsed.Value;
        var identity = await identityProvider.FindByLogin(login, cancellationToken);

        if (identity is null)
            return IdentityErrors.InvalidCredentials;

        if (!await userRepository.IsIdentityLinkedToActiveUser(identity.Id, cancellationToken))
            return IdentityErrors.InvalidCredentials;

        return await identityProvider.RequestTokens(login, request.Password, cancellationToken);
    }
}
