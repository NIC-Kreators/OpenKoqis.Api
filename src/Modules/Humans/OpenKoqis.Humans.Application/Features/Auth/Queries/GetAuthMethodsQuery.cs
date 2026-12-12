using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.Features.Auth.Queries;

public class GetAuthMethodsQueryRequest : IQuery<ErrorOr<AuthMethodsDto>>;

public class GetAuthMethodsQueryHandler(IAuthFlowProvider authFlowProvider)
    : IQueryHandler<GetAuthMethodsQueryRequest, ErrorOr<AuthMethodsDto>>
{
    public async ValueTask<ErrorOr<AuthMethodsDto>> Handle(
        GetAuthMethodsQueryRequest request,
        CancellationToken cancellationToken)
        => await authFlowProvider.GetMethods(cancellationToken);
}
