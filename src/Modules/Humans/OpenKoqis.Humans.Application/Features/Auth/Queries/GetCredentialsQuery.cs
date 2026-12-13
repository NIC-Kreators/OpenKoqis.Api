using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Queries;

/// <summary>
/// Queries the sign-in credentials currently configured for <see cref="IdentityId"/>.
/// </summary>
public class GetCredentialsQueryRequest : IQuery<ErrorOr<UserCredentialsDto>>
{
    public required string IdentityId { get; init; }
}

/// <summary>
/// Loads configured sign-in credentials and lockout-safe removal flags via <see cref="IAuthFlowProvider"/>.
/// </summary>
public class GetCredentialsQueryHandler(IAuthFlowProvider authFlowProvider)
    : IQueryHandler<GetCredentialsQueryRequest, ErrorOr<UserCredentialsDto>>
{
    public async ValueTask<ErrorOr<UserCredentialsDto>> Handle(
        GetCredentialsQueryRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.IdentityId))
            return AuthFlowErrors.InvalidSession;

        return await authFlowProvider.GetCredentials(request.IdentityId, cancellationToken);
    }
}
