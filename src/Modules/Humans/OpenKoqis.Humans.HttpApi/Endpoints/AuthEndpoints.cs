using ErrorOr;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Queries;
using OpenKoqis.Humans.HttpApi.Contracts;
using OpenKoqis.Humans.HttpApi.RootSetup;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Results;

namespace OpenKoqis.Humans.HttpApi.Endpoints;

internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/root", CreateRootAdmin)
            .AllowAnonymous()
            .WithName("CreateRootAdmin")
            .WithSummary("Create root admin")
            .WithDescription(
                "Creates the initial root administrator account and returns a token pair. "
                + "Authorized by the one-time root setup token; succeeds only while no root user exists.")
            .Produces<CreateRootAdminResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/sign-in", SignIn)
            .AllowAnonymous()
            .WithName("SignIn")
            .WithSummary("Sign in")
            .WithDescription("Authenticates a user with a login and password and returns an access and refresh token pair.")
            .Produces<TokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/refresh", Refresh)
            .AllowAnonymous()
            .WithName("RefreshTokens")
            .WithSummary("Refresh tokens")
            .WithDescription("Exchanges a valid refresh token for a new access and refresh token pair.")
            .Produces<TokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/sign-out", SignOut)
            .AllowAnonymous()
            .WithName("SignOut")
            .WithSummary("Sign out")
            .WithDescription("Revokes the session associated with the provided refresh token.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/me", GetCurrentUser)
            .RequireCaller()
            .WithName("GetCurrentUser")
            .WithSummary("Get current user")
            .WithDescription("Returns the profile of the currently signed-in user along with their effective access permissions.")
            .Produces<CurrentUserResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> CreateRootAdmin(
        CreateRootAdminRequest request,
        RootSetupToken setupToken,
        ISender sender,
        CancellationToken ct)
    {
        if (!setupToken.Matches(request.SetupToken))
        {
            return new List<Error> { RootSetupErrors.InvalidToken }.ToProblem();
        }

        var result = await sender.Send(
            new CreateRootAdminCommandRequest
            {
                Login = request.Login,
                FullName = request.FullName,
                Password = request.Password,
            },
            ct);

        return result.Match(
            value => TypedResults.Created(
                $"/api/v1/users/{value.User.Id.Value}",
                new CreateRootAdminResponse(UserResponse.From(value.User), TokensResponse.From(value.Tokens))),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> SignIn(SignInRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(
            new SignInCommandRequest { Login = request.Login, Password = request.Password },
            ct);

        return result.Match(
            tokens => (IResult)TypedResults.Ok(TokensResponse.From(tokens)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> Refresh(RefreshTokensRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(
            new RefreshTokensCommandRequest { RefreshToken = request.RefreshToken },
            ct);

        return result.Match(
            tokens => (IResult)TypedResults.Ok(TokensResponse.From(tokens)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> SignOut(SignOutRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(
            new SignOutCommandRequest { RefreshToken = request.RefreshToken },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> GetCurrentUser(HttpContext httpContext, ISender sender, CancellationToken ct)
    {
        var identityId = httpContext.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(identityId))
        {
            return new List<Error> { AuthErrors.MissingSubject }.ToProblem();
        }

        var result = await sender.Send(new GetCurrentUserQueryRequest { IdentityId = identityId }, ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(CurrentUserResponse.From(value)),
            errors => errors.ToProblem());
    }
}
