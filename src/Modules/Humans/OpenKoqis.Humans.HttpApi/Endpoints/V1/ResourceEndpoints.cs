using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenKoqis.Humans.Application.Authorization;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.HttpApi.Endpoints.V1;

internal static class ResourceEndpoints
{
    public static IEndpointRouteBuilder MapResourceEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/resources").WithTags("Resources");

        group.MapGet("/", GetResources)
            .RequireAccess(RoleResource.Name, RoleResource.Read)
            .WithName("GetResources")
            .WithSummary("List resources")
            .WithDescription(
                "Lists all registered resources sorted by name, along with the allowed permissions "
                + "that can be granted on each.")
            .Produces<IReadOnlyList<ResourceResponse>>();

        return api;
    }

    private static IResult GetResources(IEnumerable<IResourceCatalog> catalogs)
    {
        IReadOnlyList<ResourceResponse> resources =
        [
            .. catalogs
                .SelectMany(catalog => catalog.All)
                .OrderBy(resource => resource.Name, StringComparer.Ordinal)
                .Select(ResourceResponse.From),
        ];

        return TypedResults.Ok(resources);
    }
}
