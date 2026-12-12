using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OpenKoqis.Humans.Application.Authorization;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Queries;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Results;
using OpenKoqis.Shared.HttpApi.Routing;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.HttpApi.Endpoints.V1;

internal static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/users").WithTags("Users");

        group.MapGet("/", GetUsers)
            .RequireAccess(UserResource.Name, UserResource.Read)
            .WithName("GetUsers")
            .WithSummary("List users")
            .WithDescription(
                "Returns a paginated list of users, optionally filtered by search text, role ID, "
                + "and soft-deletion state (defaults to active users).")
            .Produces<PageResponse<UserResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{id:guid}", GetUserById)
            .RequireAccess(UserResource.Name, UserResource.Read)
            .WithName("GetUserById")
            .WithSummary("Get user")
            .WithDescription(
                "Returns a single user by their identifier, including profile details, "
                + "assigned role, and dedicated access.")
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateUser)
            .RequireAccess(UserResource.Name, UserResource.Create)
            .RequireAccess(UserResource.Name, UserResource.Grant)
            .WithName("CreateUser")
            .WithSummary("Create user")
            .WithDescription(
                "Creates a new user account with profile details, optional role assignment, and dedicated access. "
                + "Non-root callers may only grant access covered by their own.")
            .Produces<CreateUserResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}/profile", UpdateProfile)
            .RequireAccess(UserResource.Name, UserResource.Edit)
            .WithName("UpdateUserProfile")
            .WithSummary("Update user profile")
            .WithDescription("Updates a user's full name, email address, and phone number.")
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}/access", UpdateAccess)
            .RequireAccess(UserResource.Name, UserResource.Grant)
            .WithName("UpdateUserAccess")
            .WithSummary("Update user access")
            .WithDescription(
                "Replaces a user's assigned role and dedicated access entries. "
                + "Non-root callers may only grant access covered by their own.")
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteUser)
            .RequireAccess(UserResource.Name, UserResource.Delete)
            .WithName("DeleteUser")
            .WithSummary("Delete user")
            .WithDescription(
                "Soft-deletes a user, revoking their active access while retaining the record "
                + "for potential restoration.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/restore", RestoreUser)
            .RequireAccess(UserResource.Name, UserResource.Delete)
            .WithName("RestoreUser")
            .WithSummary("Restore user")
            .WithDescription("Restores a previously soft-deleted user account to active status.")
            .Produces<UserResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> GetUsers(
        [FromQuery] string? search,
        [FromQuery] Guid? roleId,
        [FromQuery] bool? isDeleted,
        [AsParameters] PageQuery paging,
        ISender sender,
        CancellationToken ct)
    {
        var (page, pageSize) = PageMapping.Resolve(paging);
        var result = await sender.Send(
            new GetUsersQueryRequest
            {
                Search = search,
                RoleId = roleId is { } role ? new RoleId(role) : null,
                IsDeleted = isDeleted ?? false,
                Page = page,
                PageSize = pageSize,
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(PageMapping.ToResponse(value, page, pageSize, UserResponse.From)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> GetUserById(Guid id, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetUserByIdQueryRequest { Id = new UserId(id) }, ct);

        return result.Match(
            user => (IResult)TypedResults.Ok(UserResponse.From(user)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> CreateUser(
        CreateUserRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new CreateUserCommandRequest
            {
                Login = request.Login,
                FullName = request.FullName,
                Email = request.Email,
                PhoneNumber = request.PhoneNumber,
                RoleId = request.RoleId is { } role ? new RoleId(role) : null,
                DedicatedAccess = request.DedicatedAccess ?? [],
                Actor = httpContext.GetCaller(),
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Created(
                $"/api/v1/users/{value.User.Id.Value}",
                new CreateUserResponse(
                    UserResponse.From(value.User),
                    value.Invite is null ? null : InviteResponse.From(value.Invite))),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> UpdateProfile(
        Guid id,
        UpdateUserProfileRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new UpdateUserProfileCommandRequest
            {
                Id = new UserId(id),
                FullName = request.FullName,
                Email = request.Email,
                PhoneNumber = request.PhoneNumber,
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(UserResponse.From(value.User)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> UpdateAccess(
        Guid id,
        UpdateUserAccessRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new UpdateUserAccessCommandRequest
            {
                Id = new UserId(id),
                RoleId = request.RoleId is { } role ? new RoleId(role) : null,
                DedicatedAccess = request.DedicatedAccess ?? [],
                Actor = httpContext.GetCaller(),
            },
            ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(UserResponse.From(value.User)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> DeleteUser(Guid id, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new DeleteUserCommandRequest { Id = new UserId(id) }, ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> RestoreUser(Guid id, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new RestoreUserCommandRequest { Id = new UserId(id) }, ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(UserResponse.From(value.User)),
            errors => errors.ToProblem());
    }
}
