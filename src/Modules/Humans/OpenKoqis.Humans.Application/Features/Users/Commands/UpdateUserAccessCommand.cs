using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Application.Features.Users.Commands;

/// <summary>
/// The full new access of the user: the role (<c>null</c> for none) and the dedicated access.
/// </summary>
public class UpdateUserAccessCommandRequest : ICommand<ErrorOr<UpdateUserAccessCommandResponse>>
{
    public required UserId Id { get; init; }
    public RoleId? RoleId { get; init; }

    /// <summary>
    /// Accesses granted to the user directly, each written as <c>resource:permission,permission</c>.
    /// </summary>
    public required IReadOnlyList<string> DedicatedAccess { get; init; }

    /// <summary>
    /// The user changing the access.
    /// </summary>
    public required Caller Actor { get; init; }
}

public record UpdateUserAccessCommandResponse
{
    public required UserDto User { get; init; }
}

/// <summary>
/// Replaces the role and dedicated access of a user and saves them. The actor cannot change their own access
/// (<see cref="UserFeatureErrors.CannotChangeOwnAccess"/>), and may only hand out accesses their own access covers:
/// every uncovered dedicated access or access of the role is returned as
/// <see cref="CallerErrors.AccessNotCovered(Access)"/> before the user is changed.
/// </summary>
public class UpdateUserAccessCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IUserRepository userRepository,
    IRoleRepository roleRepository) : ICommandHandler<UpdateUserAccessCommandRequest, ErrorOr<UpdateUserAccessCommandResponse>>
{
    public async ValueTask<ErrorOr<UpdateUserAccessCommandResponse>> Handle(UpdateUserAccessCommandRequest request, CancellationToken cancellationToken)
    {
        List<Error> inputErrors = [];
        List<Access> accesses = [];

        foreach (var raw in request.DedicatedAccess)
        {
            var parsed = Access.Parse(raw);

            if (parsed.IsError)
                inputErrors.AddRange(parsed.Errors);
            else
                accesses.Add(parsed.Value);
        }

        if (request.DedicatedAccess.Count is 0)
            inputErrors.Add(UserErrors.AtLeastOneAccessShouldBeDefined);

        if (request.RoleId == default(RoleId))
            inputErrors.Add(UserErrors.EmptyRoleId);

        if (inputErrors.Count is not 0)
            return inputErrors;

        if (request.Actor.UserId == request.Id)
            return UserFeatureErrors.CannotChangeOwnAccess;

        var uncovered = UncoveredBy(request.Actor, accesses);

        if (uncovered.Count is not 0)
            return uncovered;

        var user = await userRepository.GetUserWithId(request.Id, cancellationToken);

        if (user is null)
            return UserFeatureErrors.NotFound(request.Id);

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

        var roleUpdated = user.UpdateRole(role);

        if (roleUpdated.IsError)
            return roleUpdated.Errors;

        var accessUpdated = user.UpdateDedicatedAccess(accesses, role);

        if (accessUpdated.IsError)
            return accessUpdated.Errors;

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

        if (saved.IsError)
            return saved.Errors;

        return new UpdateUserAccessCommandResponse { User = UserDto.FromUser(user, role) };
    }

    private static List<Error> UncoveredBy(Caller actor, IEnumerable<Access> accesses)
        => [.. accesses.Where(a => !actor.Covers(a)).Select(CallerErrors.AccessNotCovered)];
}
