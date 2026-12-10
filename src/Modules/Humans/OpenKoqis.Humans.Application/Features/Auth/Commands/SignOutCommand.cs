using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class SignOutCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string RefreshToken { get; init; }
}

/// <summary>
/// Ends the session a refresh token belongs to. A blank token has no session to end, so it succeeds without
/// reaching the identity provider, as does a token that is already invalid.
/// </summary>
public class SignOutCommandHandler(IIdentityProvider identityProvider)
    : ICommandHandler<SignOutCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(SignOutCommandRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result.Success;

        return await identityProvider.RevokeTokens(request.RefreshToken, cancellationToken);
    }
}
