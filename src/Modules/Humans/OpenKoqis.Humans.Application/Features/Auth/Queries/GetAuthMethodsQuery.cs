using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.Features.Auth.Queries;

/// <summary>
/// Queries the sign-in methods currently enabled in the identity provider.
/// </summary>
public class GetAuthMethodsQueryRequest : IQuery<ErrorOr<AuthMethodsDto>>;

/// <summary>
/// Returns the enabled sign-in methods from <see cref="IAuthFlowProvider"/>.
/// </summary>
public class GetAuthMethodsQueryHandler(IAuthFlowProvider authFlowProvider)
    : IQueryHandler<GetAuthMethodsQueryRequest, ErrorOr<AuthMethodsDto>>
{
    public async ValueTask<ErrorOr<AuthMethodsDto>> Handle(
        GetAuthMethodsQueryRequest request,
        CancellationToken cancellationToken)
        => await authFlowProvider.GetMethods(cancellationToken);
}
