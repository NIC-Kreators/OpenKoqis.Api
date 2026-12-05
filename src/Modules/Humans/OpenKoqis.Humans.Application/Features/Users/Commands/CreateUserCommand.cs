using ErrorOr;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Features.Users.Commands;

public class CreateUserCommandRequest : ICommand<ErrorOr<CreateUserCommandResponse>>
{
    public required string Login { get; init; }
    public required string FullName { get; init; }

    /// <summary>
    /// Password of the identity to create or enable. Required and non-blank when no identity with
    /// <see cref="Login"/> exists or the existing one is disabled; must be <c>null</c> when the existing one is
    /// enabled — any string, a blank one included, is rejected then.
    /// </summary>
    public string? Password { get; init; }

    public string? Email { get; init; }
    public string? PhoneNumber { get; init; }
    public RoleId? RoleId { get; init; }

    /// <summary>
    /// Accesses granted to the user directly, each written as <c>resource:permission,permission</c>.
    /// </summary>
    public required IReadOnlyList<string> DedicatedAccess { get; init; }

    /// <summary>
    /// The user creating the new user.
    /// </summary>
    public required Caller Actor { get; init; }
}

public record CreateUserCommandResponse
{
    public required UserDto User { get; init; }
}

/// <summary>
/// Creates a regular user linked to the identity with the given login. When no such identity exists and
/// <see cref="HumansOptions.IsIdentityCreationAllowed"/> is set, the identity is created first; if the user is then
/// not saved, that identity is deleted again unless a persisted user is linked to it. An existing identity that is
/// disabled is given the request's password and enabled when <see cref="HumansOptions.IsIdentityCreationAllowed"/>
/// is set, and fails with <see cref="IdentityErrors.Disabled(Login)"/> otherwise; if the user is then not saved, the
/// identity is disabled again and never deleted. After the user is saved, its access is pushed through
/// <see cref="IAccessProjection"/>. The actor may only hand out accesses their own access covers: every uncovered
/// dedicated access or access of the role is returned as <see cref="CallerErrors.AccessNotCovered(Access)"/> before
/// the identity provider is called.
/// </summary>
public class CreateUserCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IUserRepository userRepository,
    IRoleRepository roleRepository,
    IIdentityProvider identityProvider,
    IAccessProjection accessProjection,
    IOptionsMonitor<HumansOptions> options,
    ILogger<CreateUserCommandHandler> logger) : ICommandHandler<CreateUserCommandRequest, ErrorOr<CreateUserCommandResponse>>
{
    public async ValueTask<ErrorOr<CreateUserCommandResponse>> Handle(CreateUserCommandRequest request, CancellationToken cancellationToken)
    {
        var parsedLogin = Login.Parse(request.Login);
        var parsedName = HumanName.Parse(request.FullName);
        var parsedEmail = request.Email is null ? null : (ErrorOr<Email>?)Email.Parse(request.Email);
        var parsedPhoneNumber = request.PhoneNumber is null ? null : (ErrorOr<PhoneNumber>?)PhoneNumber.Parse(request.PhoneNumber);
        var parsedAccesses = request.DedicatedAccess.Select(Access.Parse).ToList();

        List<Error> inputErrors =
        [
            .. parsedLogin.ErrorsOrEmptyList,
            .. parsedName.ErrorsOrEmptyList,
            .. parsedEmail?.ErrorsOrEmptyList ?? [],
            .. parsedPhoneNumber?.ErrorsOrEmptyList ?? [],
            .. parsedAccesses.SelectMany(a => a.ErrorsOrEmptyList),
        ];

        if (request.DedicatedAccess.Count is 0)
            inputErrors.Add(UserErrors.AtLeastOneAccessShouldBeDefined);

        if (request.RoleId == default(RoleId))
            inputErrors.Add(UserErrors.EmptyRoleId);

        if (inputErrors.Count is not 0)
            return inputErrors;

        var uncovered = UncoveredBy(request.Actor, parsedAccesses.Select(a => a.Value));

        if (uncovered.Count is not 0)
            return uncovered;

        var login = parsedLogin.Value;

        Role? role = null;

        if (request.RoleId is { } roleId)
        {
            role = await roleRepository.GetRoleWithId(roleId, cancellationToken);

            if (role is null)
                return RoleFeatureErrors.NotFound(roleId);

            var uncoveredByRole = UncoveredBy(request.Actor, role.Accesses);

            if (uncoveredByRole.Count is not 0)
                return uncoveredByRole;
        }

        Identity? createdIdentity = null;
        string? enabledIdentityId = null;
        var isCommitted = false;

        try
        {
            var identity = await identityProvider.FindByLogin(login, cancellationToken);

            if (identity is null)
            {
                if (!options.CurrentValue.IsIdentityCreationAllowed)
                    return IdentityErrors.NotFound(login);

                if (string.IsNullOrWhiteSpace(request.Password))
                    return IdentityErrors.EmptyPassword;

                var created = await identityProvider.Create(login, request.Password, cancellationToken);

                if (created.IsError)
                    return created.Errors;

                identity = createdIdentity = created.Value;
            }
            else
            {
                if (await userRepository.IsIdentityLinked(identity.Id, cancellationToken))
                    return UserErrors.IdentityAlreadyLinked(identity.Id);

                if (identity.IsEnabled)
                {
                    if (request.Password is not null)
                        return UserFeatureErrors.PasswordNotAllowedForExistingIdentity;
                }
                else
                {
                    if (!options.CurrentValue.IsIdentityCreationAllowed)
                        return IdentityErrors.Disabled(login);

                    if (string.IsNullOrWhiteSpace(request.Password))
                        return IdentityErrors.EmptyPassword;

                    var passwordSet = await identityProvider.SetPassword(identity.Id, request.Password, cancellationToken);

                    if (passwordSet.IsError)
                        return passwordSet.Errors;

                    var enabled = await identityProvider.SetEnabled(identity.Id, true, cancellationToken);

                    if (enabled.IsError)
                        return enabled.Errors;

                    enabledIdentityId = identity.Id;
                }
            }

            var user = User.Create(new User.CreationAttributes
            {
                Login = login,
                IdentityId = identity.Id,
                Name = parsedName.Value,
                RoleId = request.RoleId,
                DedicatedAccess = parsedAccesses.Select(a => a.Value),
                Email = parsedEmail?.Value,
                PhoneNumber = parsedPhoneNumber?.Value,
            });

            if (user.IsError)
                return user.Errors;

            userRepository.Add(user.Value);

            var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

            if (saved.IsError)
                return saved.Errors;

            isCommitted = true;

            if (!await TryProjectAccessAsync(user.Value, role, cancellationToken))
                return UserFeatureErrors.AccessProjectionFailed(user.Value.Id);

            return new CreateUserCommandResponse { User = UserDto.FromUser(user.Value, role) };
        }
        finally
        {
            if (!isCommitted && createdIdentity is not null)
                await IdentityCompensation.DeleteUnlessLinkedAsync(
                    identityProvider, userRepository, createdIdentity, "user creation", logger);

            if (!isCommitted && enabledIdentityId is not null)
                await DisableUnlessLinkedAsync(enabledIdentityId);
        }
    }

    private static List<Error> UncoveredBy(Caller actor, IEnumerable<Access> accesses)
        => [.. accesses.Where(a => !actor.Covers(a)).Select(CallerErrors.AccessNotCovered)];

    /// <summary>
    /// Disables the identity again after a creation that was not saved, unless a persisted user is linked to it: the
    /// save may have committed before failing, or a concurrent run may have linked its user to the same identity, and
    /// disabling it then would leave a user that cannot sign in. Uses <see cref="CancellationToken.None"/> so it
    /// completes even when the request was cancelled, and never throws, so it cannot replace the original failure.
    /// </summary>
    private async Task DisableUnlessLinkedAsync(string identityId)
    {
        try
        {
            if (await userRepository.IsIdentityLinked(identityId, CancellationToken.None))
            {
                logger.LogWarning(
                    "Kept identity {IdentityId} enabled after user creation failed: a persisted user is linked to it",
                    identityId);

                return;
            }

            var disabled = await identityProvider.SetEnabled(identityId, false, CancellationToken.None);

            if (disabled.IsError)
                logger.LogError(
                    "Failed to disable identity {IdentityId} again after user creation failed; it stays enabled in the identity provider. Errors: {Errors}",
                    identityId,
                    disabled.Errors);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to disable identity {IdentityId} again after user creation failed; it stays enabled in the identity provider",
                identityId);
        }
    }

    private async Task<bool> TryProjectAccessAsync(User user, Role? role, CancellationToken cancellationToken)
    {
        try
        {
            var projected = await accessProjection.UserAccessChanged(user, role, cancellationToken);

            if (!projected.IsError)
                return true;

            logger.LogError(
                "User {UserId} was saved, but projecting its access failed. Errors: {Errors}",
                user.Id,
                projected.Errors);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "User {UserId} was saved, but projecting its access threw", user.Id);
        }

        return false;
    }
}
