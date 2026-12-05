using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class RefreshTokensCommandRequest : ICommand<ErrorOr<TokensDto>>
{
    public required string RefreshToken { get; init; }
}

/// <summary>
/// Exchanges a refresh token for a new pair of tokens. A blank token fails with
/// <see cref="IdentityErrors.InvalidRefreshToken"/> without reaching the identity provider.
/// </summary>
public class RefreshTokensCommandHandler(IIdentityProvider identityProvider)
    : ICommandHandler<RefreshTokensCommandRequest, ErrorOr<TokensDto>>
{
    public async ValueTask<ErrorOr<TokensDto>> Handle(RefreshTokensCommandRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return IdentityErrors.InvalidRefreshToken;

        return await identityProvider.RefreshTokens(request.RefreshToken, cancellationToken);
    }
}
