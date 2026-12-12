using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

/// <summary>
/// Starts an email one-time code sign-in flow for the given login.
/// </summary>
public class StartEmailCodeSignInCommandRequest : ICommand<ErrorOr<EmailCodeChallengeDto>>
{
    public required string Login { get; init; }
}

/// <summary>
/// Validates the login and delegates starting an email one-time code sign-in flow to <see cref="IAuthFlowProvider"/>.
/// </summary>
public class StartEmailCodeSignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<StartEmailCodeSignInCommandRequest, ErrorOr<EmailCodeChallengeDto>>
{
    public async ValueTask<ErrorOr<EmailCodeChallengeDto>> Handle(
        StartEmailCodeSignInCommandRequest request,
        CancellationToken cancellationToken)
    {
        var parsedLogin = Login.Parse(request.Login);
        if (parsedLogin.IsError)
            return parsedLogin.Errors;

        return await authFlowProvider.StartEmailCodeSignIn(parsedLogin.Value, cancellationToken);
    }
}

/// <summary>
/// Completes an email one-time code sign-in flow using the flow id, login, and emailed code.
/// </summary>
public class FinishEmailCodeSignInCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string FlowId { get; init; }
    public required string Login { get; init; }
    public required string Code { get; init; }
}

/// <summary>
/// Validates the inputs and completes an email one-time code sign-in flow via <see cref="IAuthFlowProvider"/>.
/// </summary>
public class FinishEmailCodeSignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<FinishEmailCodeSignInCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(
        FinishEmailCodeSignInCommandRequest request,
        CancellationToken cancellationToken)
    {
        var parsedLogin = Login.Parse(request.Login);
        List<Error> errors = [.. parsedLogin.ErrorsOrEmptyList];

        if (string.IsNullOrWhiteSpace(request.FlowId))
            errors.Add(AuthFlowErrors.InvalidFlow);

        if (string.IsNullOrWhiteSpace(request.Code))
            errors.Add(AuthFlowErrors.InvalidCode);

        if (errors.Count is not 0)
            return errors;

        return await authFlowProvider.FinishEmailCodeSignIn(
            request.FlowId,
            parsedLogin.Value,
            request.Code,
            cancellationToken);
    }
}
