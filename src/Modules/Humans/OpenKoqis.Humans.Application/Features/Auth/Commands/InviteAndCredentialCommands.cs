using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

/// <summary>
/// Redeems a one-time invite (recovery flow and code) to open a privileged session for credential setup.
/// </summary>
public class AcceptInviteCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string FlowId { get; init; }
    public required string Code { get; init; }
}

/// <summary>
/// Validates and redeems a one-time invite via <see cref="IAuthFlowProvider"/>.
/// </summary>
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

/// <summary>
/// Sets or changes the password for the identity owning <see cref="SessionCredential"/>.
/// </summary>
public class SetPasswordCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string Password { get; init; }
}

/// <summary>
/// Validates the session and password, then updates the password via <see cref="IAuthFlowProvider"/>.
/// </summary>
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

/// <summary>
/// Starts passkey (WebAuthn) registration for the identity owning <see cref="SessionCredential"/>.
/// </summary>
public class StartPasskeyRegistrationCommandRequest : ICommand<ErrorOr<PasskeyChallengeDto>>
{
    public required string SessionCredential { get; init; }
}

/// <summary>
/// Initiates passkey registration for the authenticated session via <see cref="IAuthFlowProvider"/>.
/// </summary>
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

/// <summary>
/// Completes passkey registration with the client's WebAuthn attestation JSON.
/// </summary>
public class FinishPasskeyRegistrationCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string FlowId { get; init; }
    public required string CredentialJson { get; init; }
}

/// <summary>
/// Completes passkey registration for the authenticated session via <see cref="IAuthFlowProvider"/>.
/// </summary>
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

/// <summary>
/// Removes the password credential from the signed-in identity.
/// </summary>
public class RemovePasswordCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string IdentityId { get; init; }
}

/// <summary>
/// Removes the password credential via <see cref="IAuthFlowProvider"/> (enforcing privileged session and lockout checks).
/// </summary>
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

/// <summary>
/// Removes a registered passkey from the signed-in identity.
/// </summary>
public class RemovePasskeyCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
    public required string IdentityId { get; init; }
    public required string CredentialId { get; init; }
}

/// <summary>
/// Removes a registered passkey via <see cref="IAuthFlowProvider"/> (enforcing privileged session and lockout checks).
/// </summary>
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
