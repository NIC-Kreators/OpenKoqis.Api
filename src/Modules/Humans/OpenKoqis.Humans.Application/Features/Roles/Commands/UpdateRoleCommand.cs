using ErrorOr;
using Mediator;
using Microsoft.Extensions.Logging;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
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
/// <see cref="CallerErrors.AccessNotCovered"/> is returned for each one that is not, before any port is called. The new
/// accesses are pushed through <see cref="IAccessProjection"/> before the role is saved; when the projection fails,
/// nothing is saved and <see cref="RoleFeatureErrors.AccessProjectionFailed"/> is returned. When the save fails, for
/// example with <see cref="RoleErrors.NameAlreadyExists"/>, the previous accesses are projected again; a failure of
/// that restoration is logged and does not replace the original outcome.
/// </summary>
public class UpdateRoleCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IRoleRepository roleRepository,
    IAccessProjection accessProjection,
    ILogger<UpdateRoleCommandHandler> logger) : ICommandHandler<UpdateRoleCommandRequest, ErrorOr<UpdateRoleCommandResponse>>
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

        var previousAccesses = role.Accesses.ToList();

        List<Error> updateErrors = [];

        var renamed = role.Rename(request.Name);

        if (renamed.IsError)
            updateErrors.AddRange(renamed.Errors);

        var replaced = role.ReplaceAccesses(accesses);

        if (replaced.IsError)
            updateErrors.AddRange(replaced.Errors);

        if (updateErrors.Count is not 0)
            return updateErrors;

        if (!await TryProjectRoleAsync(role, cancellationToken))
            return RoleFeatureErrors.AccessProjectionFailed(role.Id);

        var isCommitted = false;

        try
        {
            var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

            if (saved.IsError)
                return saved.Errors;

            isCommitted = true;

            return new UpdateRoleCommandResponse { Role = RoleDto.FromRole(role) };
        }
        finally
        {
            if (!isCommitted)
                await RestoreProjectionAsync(role, previousAccesses);
        }
    }

    private async Task<bool> TryProjectRoleAsync(Role role, CancellationToken cancellationToken)
    {
        try
        {
            var projected = await accessProjection.RoleChanged(role, cancellationToken);

            if (!projected.IsError)
                return true;

            logger.LogError(
                "Projecting role {RoleId} failed; the role was not saved. Errors: {Errors}",
                role.Id,
                projected.Errors);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Projecting role {RoleId} threw; the role was not saved", role.Id);
        }

        return false;
    }

    /// <summary>
    /// Projects the previous accesses of a role whose update was not saved. Uses <see cref="CancellationToken.None"/>
    /// so it completes even when the request was cancelled, and never throws, so it cannot replace the original failure.
    /// </summary>
    private async Task RestoreProjectionAsync(Role role, IReadOnlyList<Access> previousAccesses)
    {
        try
        {
            var reverted = role.ReplaceAccesses(previousAccesses);

            if (reverted.IsError)
            {
                logger.LogError(
                    "Failed to revert the accesses of role {RoleId} after its update was not saved; the new accesses stay in the identity provider. Errors: {Errors}",
                    role.Id,
                    reverted.Errors);

                return;
            }

            var restored = await accessProjection.RoleChanged(role, CancellationToken.None);

            if (restored.IsError)
                logger.LogError(
                    "Failed to restore the projection of role {RoleId} after its update was not saved; the new accesses stay in the identity provider. Errors: {Errors}",
                    role.Id,
                    restored.Errors);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to restore the projection of role {RoleId} after its update was not saved; the new accesses stay in the identity provider",
                role.Id);
        }
    }
}
