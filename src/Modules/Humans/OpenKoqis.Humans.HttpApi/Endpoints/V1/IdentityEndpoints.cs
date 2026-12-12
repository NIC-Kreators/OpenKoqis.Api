using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenKoqis.Humans.Application.Authorization;
using OpenKoqis.Humans.Application.Features.Users.Queries;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Results;
using OpenKoqis.Shared.HttpApi.Routing;

namespace OpenKoqis.Humans.HttpApi.Endpoints.V1;

internal static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/identities").WithTags("Identities");

        group.MapGet("/", SearchIdentities)
            .RequireAccess(IdentityResource.Name, IdentityResource.Read)
            .WithName("SearchIdentities")
            .WithSummary("Search identities")
            .WithDescription(
                "Searches identity-provider accounts by query term with pagination to find accounts "
                + "that can be linked to a user.")
            .Produces<PageResponse<IdentityResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return api;
    }

    private static async Task<IResult> SearchIdentities(
        [FromQuery] string? term,
        [AsParameters] PageQuery paging,
        ISender sender,
        CancellationToken ct)
    {
        var (page, pageSize) = PageMapping.Resolve(paging);
        var result = await sender.Send(
            new SearchIdentitiesQueryRequest { Term = term ?? string.Empty, Page = page, PageSize = pageSize },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(PageMapping.ToResponse(value, page, pageSize, IdentityResponse.From)),
            errors => errors.ToProblem());
    }
}
