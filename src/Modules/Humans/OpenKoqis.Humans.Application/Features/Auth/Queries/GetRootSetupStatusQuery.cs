using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users;

namespace OpenKoqis.Humans.Application.Features.Auth.Queries;

/// <summary>
/// Queries whether the initial root administrator account has been configured.
/// </summary>
public class GetRootSetupStatusQueryRequest : IQuery<ErrorOr<RootSetupStatusDto>>;

/// <summary>
/// Returns whether the initial root administrator account has been configured.
/// </summary>
public class GetRootSetupStatusQueryHandler(IUserReadStore userReadStore)
    : IQueryHandler<GetRootSetupStatusQueryRequest, ErrorOr<RootSetupStatusDto>>
{
    public async ValueTask<ErrorOr<RootSetupStatusDto>> Handle(
        GetRootSetupStatusQueryRequest request,
        CancellationToken cancellationToken)
        => new RootSetupStatusDto(await userReadStore.IsRootConfigured(cancellationToken));
}
