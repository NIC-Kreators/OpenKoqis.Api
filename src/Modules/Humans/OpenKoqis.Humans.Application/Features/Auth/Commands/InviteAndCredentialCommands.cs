using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

public class AcceptInviteCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string FlowId { get; init; }
    public required string Code { get; init; }
}

public class AcceptInviteCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<AcceptInviteCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(
        AcceptInviteCommandRequest request,
        CancellationToken cancellationToken)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(request.FlowId))
            errors.Add(AuthFlowErrors.InvalidFlow);

        if (string.IsNullOrWhiteSpace(request.Code))
            errors.Add(AuthFlowErrors.InvalidCode);

        if (errors.Count is not 0)
            return errors;

        return await authFlowProvider.AcceptInvite(request.FlowId, request.Code, cancellationToken);
    }
}

public class SetPasswordCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string Password { get; init; }
}

public class SetPasswordCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<SetPasswordCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(
        SetPasswordCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential))
            return AuthFlowErrors.InvalidSession;

        if (string.IsNullOrWhiteSpace(request.Password))
            return IdentityErrors.EmptyPassword;

        return await authFlowProvider.SetPassword(request.SessionCredential, request.Password, cancellationToken);
    }
}

public class StartPasskeyRegistrationCommandRequest : ICommand<ErrorOr<PasskeyChallengeDto>>
{
    public required string SessionCredential { get; init; }
}

public class StartPasskeyRegistrationCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<StartPasskeyRegistrationCommandRequest, ErrorOr<PasskeyChallengeDto>>
{
    public async ValueTask<ErrorOr<PasskeyChallengeDto>> Handle(
        StartPasskeyRegistrationCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential))
            return AuthFlowErrors.InvalidSession;

        return await authFlowProvider.StartPasskeyRegistration(request.SessionCredential, cancellationToken);
    }
}

public class FinishPasskeyRegistrationCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string FlowId { get; init; }
    public required string CredentialJson { get; init; }
}

public class FinishPasskeyRegistrationCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<FinishPasskeyRegistrationCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(
        FinishPasskeyRegistrationCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential))
            return AuthFlowErrors.InvalidSession;

        if (string.IsNullOrWhiteSpace(request.FlowId) || string.IsNullOrWhiteSpace(request.CredentialJson))
            return AuthFlowErrors.InvalidFlow;

        return await authFlowProvider.FinishPasskeyRegistration(
            request.SessionCredential,
            request.FlowId,
            request.CredentialJson,
            cancellationToken);
    }
}

public class RemovePasswordCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string IdentityId { get; init; }
}

public class RemovePasswordCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<RemovePasswordCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(
        RemovePasswordCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential) || string.IsNullOrWhiteSpace(request.IdentityId))
            return AuthFlowErrors.InvalidSession;

        return await authFlowProvider.RemovePassword(request.SessionCredential, request.IdentityId, cancellationToken);
    }
}

public class RemovePasskeyCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string IdentityId { get; init; }
    public required string CredentialId { get; init; }
}

public class RemovePasskeyCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<RemovePasskeyCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(
        RemovePasskeyCommandRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential) || string.IsNullOrWhiteSpace(request.IdentityId))
            return AuthFlowErrors.InvalidSession;

        if (string.IsNullOrWhiteSpace(request.CredentialId))
            return AuthFlowErrors.CredentialNotFound;

        return await authFlowProvider.RemovePasskey(
            request.SessionCredential,
            request.IdentityId,
            request.CredentialId,
            cancellationToken);
    }
}
