using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Features.Roles.Commands;

public class UpdateRoleCommandRequest : ICommand<ErrorOr<UpdateRoleCommandResponse>>
{
    public required RoleId Id { get; init; }
    public required string Name { get; init; }

    /// <summary>
    /// The full new set of accesses of the role, each written as <c>resource:permission,permission</c>.
    /// </summary>
    public required IReadOnlyList<string> Accesses { get; init; }

    /// <summary>
    /// The user performing the update.
    /// </summary>
    public required Caller Actor { get; init; }
}

public record UpdateRoleCommandResponse
{
    public required RoleDto Role { get; init; }
}

/// <summary>
/// Renames a role and replaces its accesses. Every access must be covered by the actor, otherwise
/// <see cref="CallerErrors.AccessNotCovered"/> is returned for each one that is not, before any port is called.
/// </summary>
public class UpdateRoleCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IRoleRepository roleRepository) : ICommandHandler<UpdateRoleCommandRequest, ErrorOr<UpdateRoleCommandResponse>>
{
    public async ValueTask<ErrorOr<UpdateRoleCommandResponse>> Handle(UpdateRoleCommandRequest request, CancellationToken cancellationToken)
    {
        var parsedAccesses = request.Accesses.Select(Access.Parse).ToList();

        List<Error> inputErrors = [.. parsedAccesses.SelectMany(a => a.ErrorsOrEmptyList)];

        if (request.Accesses.Count is 0)
            inputErrors.Add(RoleErrors.AtLeastOneAccessShouldBeDefined);

        if (inputErrors.Count is not 0)
            return inputErrors;

        var accesses = parsedAccesses.Select(a => a.Value).ToList();

        List<Error> uncovered = [.. accesses
            .Where(a => !request.Actor.Covers(a))
            .Select(CallerErrors.AccessNotCovered)];

        if (uncovered.Count is not 0)
            return uncovered;

        var role = await roleRepository.GetRoleWithId(request.Id, cancellationToken);

        if (role is null)
            return RoleFeatureErrors.NotFound(request.Id);

        List<Error> updateErrors = [];

        var renamed = role.Rename(request.Name);

        if (renamed.IsError)
            updateErrors.AddRange(renamed.Errors);

        var replaced = role.ReplaceAccesses(accesses);

        if (replaced.IsError)
            updateErrors.AddRange(replaced.Errors);

        if (updateErrors.Count is not 0)
            return updateErrors;

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

        if (saved.IsError)
            return saved.Errors;

        return new UpdateRoleCommandResponse { Role = RoleDto.FromRole(role) };
    }
}
