using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace OpenKoqis.Shared.HttpApi.Routing;

/// <summary>
/// Route groups shared by every module's endpoints.
/// </summary>
public static class ApiRouteExtensions
{
    /// <summary>
    /// The route group every version 1 endpoint is mapped under: <c>/api/v1</c>.
    /// </summary>
    public static RouteGroupBuilder MapApiV1(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        return endpoints.MapGroup("/api/v1");
    }
}
