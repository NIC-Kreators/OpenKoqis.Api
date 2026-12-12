using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class StartPasskeySignInCommandRequest : ICommand<ErrorOr<PasskeyChallengeDto>>;

public class StartPasskeySignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<StartPasskeySignInCommandRequest, ErrorOr<PasskeyChallengeDto>>
{
    public async ValueTask<ErrorOr<PasskeyChallengeDto>> Handle(
        StartPasskeySignInCommandRequest request,
        CancellationToken cancellationToken)
        => await authFlowProvider.StartPasskeySignIn(cancellationToken);
}

public class FinishPasskeySignInCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string FlowId { get; init; }
    public required string CredentialJson { get; init; }
}

public class FinishPasskeySignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<FinishPasskeySignInCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(
        FinishPasskeySignInCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FlowId) || string.IsNullOrWhiteSpace(request.CredentialJson))
            return AuthFlowErrors.InvalidFlow;

        return await authFlowProvider.FinishPasskeySignIn(request.FlowId, request.CredentialJson, cancellationToken);
    }
}
