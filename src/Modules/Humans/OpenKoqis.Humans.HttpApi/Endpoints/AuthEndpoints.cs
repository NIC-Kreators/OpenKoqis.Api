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
            .WithSummary("Creates the root administrator, authorized by the root setup token.")
            .Produces<CreateRootAdminResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/sign-in", SignIn)
            .AllowAnonymous()
            .WithName("SignIn")
            .WithSummary("Signs a user in with a login and password.")
            .Produces<TokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/refresh", Refresh)
            .AllowAnonymous()
            .WithName("RefreshTokens")
            .WithSummary("Exchanges a refresh token for a new token pair.")
            .Produces<TokensResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/sign-out", SignOut)
            .AllowAnonymous()
            .WithName("SignOut")
            .WithSummary("Ends the session a refresh token belongs to.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/me", GetCurrentUser)
            .RequireCaller()
            .WithName("GetCurrentUser")
            .WithSummary("Returns the signed-in user and the access they hold.")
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
            return new List<Error>
            {
                Error.Unauthorized("Auth.MissingSubject", "The access token has no subject claim."),
            }.ToProblem();
        }

        var result = await sender.Send(new GetCurrentUserQueryRequest { IdentityId = identityId }, ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(CurrentUserResponse.From(value)),
            errors => errors.ToProblem());
    }
}
