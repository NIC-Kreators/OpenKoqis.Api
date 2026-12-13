using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Roles.Errors;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Features.Roles.Commands;

public class CreateRoleCommandRequest : ICommand<ErrorOr<CreateRoleCommandResponse>>
{
    public required string Name { get; init; }

    /// <summary>
    /// Accesses the role bundles, each written as <c>resource:permission,permission</c>.
    /// </summary>
    public required IReadOnlyList<string> Accesses { get; init; }

    /// <summary>
    /// The user creating the role.
    /// </summary>
    public required Caller Actor { get; init; }
}

public record CreateRoleCommandResponse
{
    public required RoleDto Role { get; init; }
}

/// <summary>
/// Creates a role. The actor may only define accesses their own access covers; every uncovered one is returned as
/// <see cref="CallerErrors.AccessNotCovered(Access)"/> before anything is saved.
/// </summary>
public class CreateRoleCommandHandler(
    IHumansUnitOfWork unitOfWork,
    IRoleRepository roleRepository) : ICommandHandler<CreateRoleCommandRequest, ErrorOr<CreateRoleCommandResponse>>
{
    public async ValueTask<ErrorOr<CreateRoleCommandResponse>> Handle(CreateRoleCommandRequest request, CancellationToken cancellationToken)
    {
        var parsedAccesses = request.Accesses.Select(Access.Parse).ToList();

        List<Error> inputErrors = [.. parsedAccesses.SelectMany(a => a.ErrorsOrEmptyList)];

        if (request.Accesses.Count is 0)
            inputErrors.Add(RoleErrors.AtLeastOneAccessShouldBeDefined);

        if (inputErrors.Count is not 0)
            return inputErrors;

        var uncovered = UncoveredBy(request.Actor, parsedAccesses.Select(a => a.Value));

        if (uncovered.Count is not 0)
            return uncovered;

        var created = Role.Create(new Role.CreationAttributes
        {
            Name = request.Name,
            Accesses = parsedAccesses.Select(a => a.Value),
            CreatedBy = request.Actor.UserId,
        });

        if (created.IsError)
            return created.Errors;

        var role = created.Value;

        roleRepository.Add(role);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);

        if (saved.IsError)
            return saved.Errors;

        return new CreateRoleCommandResponse { Role = RoleDto.FromRole(role) };
    }

    private static List<Error> UncoveredBy(Caller actor, IEnumerable<Access> accesses)
        => [.. accesses.Where(a => !actor.Covers(a)).Select(CallerErrors.AccessNotCovered)];
}
