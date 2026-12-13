using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

/// <summary>
/// Signs a user in with a login and password.
/// </summary>
public class SignInCommandRequest : ICommand<ErrorOr<AuthSessionDto>>
{
    public required string Login { get; init; }
    public required string Password { get; init; }
}

/// <summary>
/// Authenticates a user with a login and password through the identity provider's API flow.
/// </summary>
public class SignInCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<SignInCommandRequest, ErrorOr<AuthSessionDto>>
{
    public async ValueTask<ErrorOr<AuthSessionDto>> Handle(SignInCommandRequest request, CancellationToken cancellationToken)
    {
        var parsedLogin = Login.Parse(request.Login);

        List<Error> inputErrors = [.. parsedLogin.ErrorsOrEmptyList];

        if (string.IsNullOrWhiteSpace(request.Password))
            inputErrors.Add(IdentityErrors.EmptyPassword);

        if (inputErrors.Count is not 0)
            return inputErrors;

        return await authFlowProvider.SignInWithPassword(parsedLogin.Value, request.Password, cancellationToken);
    }
}
