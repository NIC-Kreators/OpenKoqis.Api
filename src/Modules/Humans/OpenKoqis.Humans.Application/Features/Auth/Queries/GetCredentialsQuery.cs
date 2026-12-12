using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Queries;

public class GetCredentialsQueryRequest : IQuery<ErrorOr<UserCredentialsDto>>
{
    public required string IdentityId { get; init; }
}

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
