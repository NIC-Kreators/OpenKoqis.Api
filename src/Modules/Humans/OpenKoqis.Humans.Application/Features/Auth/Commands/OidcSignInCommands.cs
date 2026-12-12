using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class StartOidcSignInCommandRequest : ICommand<ErrorOr<OidcStartDto>>
{
    public required string ProviderId { get; init; }
    public required Uri ReturnTo { get; init; }
}

public class StartOidcSignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<StartOidcSignInCommandRequest, ErrorOr<OidcStartDto>>
{
    public async ValueTask<ErrorOr<OidcStartDto>> Handle(
        StartOidcSignInCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ProviderId))
            return AuthFlowErrors.InvalidFlow;

        return await authFlowProvider.StartOidcSignIn(request.ProviderId, request.ReturnTo, cancellationToken);
    }
}

public class CompleteOidcSignInCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string StateId { get; init; }
    public required string ReturnToCode { get; init; }
}

public class CompleteOidcSignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<CompleteOidcSignInCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(
        CompleteOidcSignInCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.StateId) || string.IsNullOrWhiteSpace(request.ReturnToCode))
            return AuthFlowErrors.OidcStateInvalid;

        return await authFlowProvider.CompleteOidcSignIn(request.StateId, request.ReturnToCode, cancellationToken);
    }
}

public class SignInWithOidcIdTokenCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string ProviderId { get; init; }
    public required string IdToken { get; init; }
    public string? Nonce { get; init; }
}

public class SignInWithOidcIdTokenCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<SignInWithOidcIdTokenCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(
        SignInWithOidcIdTokenCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ProviderId) || string.IsNullOrWhiteSpace(request.IdToken))
            return AuthFlowErrors.InvalidFlow;

        return await authFlowProvider.SignInWithOidcIdToken(
            request.ProviderId,
            request.IdToken,
            request.Nonce,
            cancellationToken);
    }
}
