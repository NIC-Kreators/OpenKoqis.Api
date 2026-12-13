using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenKoqis.Humans.Application.Authorization;
using OpenKoqis.Humans.Application.Features.Roles.Commands;
using OpenKoqis.Humans.Application.Features.Roles.Queries;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Results;
using OpenKoqis.Shared.HttpApi.Routing;

namespace OpenKoqis.Humans.HttpApi.Endpoints.V1;

internal static class RoleEndpoints
{
    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/roles").WithTags("Roles");

        group.MapGet("/", GetRoles)
            .RequireAccess(RoleResource.Name, RoleResource.Read)
            .WithName("GetRoles")
            .WithSummary("List roles")
            .WithDescription(
                "Returns a paginated list of roles, optionally filtered by a search term, "
                + "including the number of users assigned to each role.")
            .Produces<PageResponse<RoleSummaryResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{id:guid}", GetRoleById)
            .RequireAccess(RoleResource.Name, RoleResource.Read)
            .WithName("GetRoleById")
            .WithSummary("Get role")
            .WithDescription(
                "Returns a single role by its identifier, including its bundled accesses "
                + "and the number of users holding it.")
            .Produces<RoleSummaryResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateRole)
            .RequireAccess(RoleResource.Name, RoleResource.Create)
            .WithName("CreateRole")
            .WithSummary("Create role")
            .WithDescription(
                "Creates a new role with a unique name and a set of bundled accesses. "
                + "Non-root callers may only grant accesses covered by their own.")
            .Produces<RoleResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", UpdateRole)
            .RequireAccess(RoleResource.Name, RoleResource.Edit)
            .WithName("UpdateRole")
            .WithSummary("Update role")
            .WithDescription(
                "Renames an existing role and replaces its bundled accesses. "
                + "Non-root callers may only grant accesses covered by their own.")
            .Produces<RoleResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", DeleteRole)
            .RequireAccess(RoleResource.Name, RoleResource.Delete)
            .WithName("DeleteRole")
            .WithSummary("Delete role")
            .WithDescription(
                "Deletes a role by its identifier. Fails with a conflict if users still hold the role "
                + "unless force=true is specified.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> GetRoles(
        [FromQuery] string? search,
        [AsParameters] PageQuery paging,
        ISender sender,
        CancellationToken ct)
    {
        var (page, pageSize) = PageMapping.Resolve(paging);
        var result = await sender.Send(
            new GetRolesQueryRequest { Search = search, Page = page, PageSize = pageSize },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(PageMapping.ToResponse(value, page, pageSize, RoleSummaryResponse.From)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> GetRoleById(Guid id, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetRoleByIdQueryRequest { Id = new RoleId(id) }, ct);

        return result.Match(
            role => (IResult)TypedResults.Ok(RoleSummaryResponse.From(role)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> CreateRole(
        CreateRoleRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new CreateRoleCommandRequest
            {
                Name = request.Name,
                Accesses = request.Accesses,
                Actor = httpContext.GetCaller(),
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Created(
                $"/api/v1/roles/{value.Role.Id.Value}",
                RoleResponse.From(value.Role)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> UpdateRole(
        Guid id,
        UpdateRoleRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new UpdateRoleCommandRequest
            {
                Id = new RoleId(id),
                Name = request.Name,
                Accesses = request.Accesses,
                Actor = httpContext.GetCaller(),
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(RoleResponse.From(value.Role)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> DeleteRole(
        Guid id,
        [FromQuery] bool? force,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new DeleteRoleCommandRequest { Id = new RoleId(id), Force = force ?? false },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }
}
