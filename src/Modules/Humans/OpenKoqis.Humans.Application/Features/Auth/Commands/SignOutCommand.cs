using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.Features.Auth.Commands;

/// <summary>
/// Revokes an active session credential in the identity provider.
/// </summary>
public class SignOutCommandRequest : ICommand<ErrorOr<Success>>
{
    public required string SessionCredential { get; init; }
}

/// <summary>
/// Revokes the active session in the identity provider. Succeeds even if the session is already invalid.
/// </summary>
public class SignOutCommandHandler(IAuthFlowProvider authFlowProvider)
    : ICommandHandler<SignOutCommandRequest, ErrorOr<Success>>
{
    public async ValueTask<ErrorOr<Success>> Handle(SignOutCommandRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionCredential))
            return Result.Success;

        return await authFlowProvider.SignOut(request.SessionCredential, cancellationToken);
    }
}
