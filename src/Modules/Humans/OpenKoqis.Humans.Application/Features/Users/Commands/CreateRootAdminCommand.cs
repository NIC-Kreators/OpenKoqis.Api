using ErrorOr;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Services;

namespace OpenKoqis.Humans.Application.Features.Users.Commands;

public class CreateRootAdminCommandRequest : ICommand<ErrorOr<CreateRootAdminCommandResponse>>
{
    public required string Login { get; init; }
    public required string FullName { get; init; }
    public string? Email { get; init; }
}

public record CreateRootAdminCommandResponse
{
    public required UserDto User { get; init; }
    public InviteDto? Invite { get; init; }
}

/// <summary>
/// Creates the root administrator account without handling credentials. The user is linked to the identity with the
/// given login, or, when <see cref="HumansOptions.IsIdentityCreationAllowed"/> is set, to a newly created
/// credential-less identity and issued a one-time invite so the root administrator can configure their own sign-in
/// method (passkey, password, or external provider). If the user is not saved, an identity created by this call is
/// deleted again unless a persisted user is linked to it.
/// </summary>
public class CreateRootAdminCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IUserRepository userRepository,
    IIdentityProvider identityProvider,
    ILockManager lockManager,
    IOptionsMonitor<HumansOptions> options,
    ILogger<CreateRootAdminCommandHandler> logger) : ICommandHandler<CreateRootAdminCommandRequest, ErrorOr<CreateRootAdminCommandResponse>>
{
    private const string LockKey = "RootAdminCreation";

    public async ValueTask<ErrorOr<CreateRootAdminCommandResponse>> Handle(CreateRootAdminCommandRequest request, CancellationToken cancellationToken)
    {
        var parsedLogin = Login.Parse(request.Login);
        var parsedName = HumanName.Parse(request.FullName);
        var parsedEmail = request.Email is null ? null : (ErrorOr<Email>?)Email.Parse(request.Email);

        List<Error> inputErrors =
        [
            .. parsedLogin.ErrorsOrEmptyList,
            .. parsedName.ErrorsOrEmptyList,
            .. parsedEmail?.ErrorsOrEmptyList ?? [],
        ];

        if (inputErrors.Count is not 0)
            return inputErrors;

        var login = parsedLogin.Value;
        var email = parsedEmail?.Value ?? login as Email;

        // Held until the method returns, so the compensation in the finally block also runs under the lock.
        await using var lease = await lockManager.TryLeaseLockAsync(LockKey, logger: logger, ct: cancellationToken);

        if (lease is null)
            return RootAdminErrors.CreationInProgress;

        if (await userRepository.IsRootAlreadyExists(cancellationToken))
            return UserErrors.RootAlreadyExists;

        Identity? createdIdentity = null;
        var isCommitted = false;

        try
        {
            var identity = await identityProvider.FindByLogin(login, cancellationToken);

            if (identity is null)
            {
                if (!options.CurrentValue.IsIdentityCreationAllowed)
                    return IdentityErrors.NotFound(login);

                var created = await identityProvider.Create(login, email, cancellationToken);

                if (created.IsError)
                    return created.Errors;

                identity = createdIdentity = created.Value;
            }
            else if (!identity.IsEnabled)
            {
                return IdentityErrors.Disabled(login);
            }

            var user = User.CreateRoot(login, identity.Id, parsedName.Value);

            if (user.IsError)
                return user.Errors;

            userRepository.Add(user.Value);

            var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

            if (saved.IsError)
                return saved.Errors;

            isCommitted = true;

            InviteDto? invite = null;
            if (createdIdentity is not null)
            {
                var inviteResult = await identityProvider.CreateInvite(identity.Id, cancellationToken);
                if (inviteResult.IsError)
                    return inviteResult.Errors;

                invite = inviteResult.Value;
            }

            return new CreateRootAdminCommandResponse
            {
                User = UserDto.FromUser(user.Value, role: null),
                Invite = invite,
            };
        }
        finally
        {
            if (!isCommitted && createdIdentity is not null)
                await IdentityCompensation.DeleteUnlessLinkedAsync(
                    identityProvider, userRepository, createdIdentity, "root admin creation", logger);
        }
    }
}
