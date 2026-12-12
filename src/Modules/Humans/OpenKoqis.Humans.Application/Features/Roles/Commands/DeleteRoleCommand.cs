using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;

namespace OpenKoqis.Humans.Application.Features.Roles.Commands;

public class DeleteRoleCommandRequest : ICommand<ErrorOr<Deleted>>
{
    public required RoleId Id { get; init; }

    /// <summary>
    /// Deletes the role even when active users are assigned to it, unassigning them. Without it, such a deletion
    /// fails with <see cref="RoleFeatureErrors.HasAssignedUsers"/>.
    /// </summary>
    public bool Force { get; init; }
}

/// <summary>
/// Deletes a role. Active users assigned to it block the deletion unless it is forced, in which case they are
/// unassigned in the same save and keep their dedicated access. Soft-deleted users assigned to it are unassigned by the
/// same save and come back without a role when restored.
/// </summary>
public class DeleteRoleCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IRoleRepository roleRepository,
    IUserRepository userRepository) : ICommandHandler<DeleteRoleCommandRequest, ErrorOr<Deleted>>
{
    public async ValueTask<ErrorOr<Deleted>> Handle(DeleteRoleCommandRequest request, CancellationToken cancellationToken)
    {
        var role = await roleRepository.GetRoleWithId(request.Id, cancellationToken);

        if (role is null)
            return RoleFeatureErrors.NotFound(request.Id);

        var users = await userRepository.GetActiveUsersWithRole(role.Id, cancellationToken);

        if (users.Count > 0 && !request.Force)
            return RoleFeatureErrors.HasAssignedUsers(role.Id, users.Count);

        foreach (var user in users)
        {
            var unassigned = user.UpdateRole(null);

            if (unassigned.IsError)
                return unassigned.Errors;
        }

        roleRepository.Remove(role);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

        if (saved.IsError)
            return saved.Errors;

        return Result.Deleted;
    }
}
