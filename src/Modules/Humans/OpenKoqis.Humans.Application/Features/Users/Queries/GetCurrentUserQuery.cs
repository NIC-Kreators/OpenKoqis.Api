using ErrorOr;
using Mediator;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users.Errors;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Features.Users.Queries;

public class GetCurrentUserQueryRequest : IQuery<ErrorOr<CurrentUserDto>>
{
    public required string IdentityId { get; init; }
}

/// <summary>
/// Returns the active user linked to the given identity-provider id, with the access they hold from their dedicated
/// access and role combined. The root user gets no listed access because they are allowed everything.
/// </summary>
public class GetCurrentUserQueryHandler(
    IUserReadStore userReadStore,
    IRoleReadStore roleReadStore) : IQueryHandler<GetCurrentUserQueryRequest, ErrorOr<CurrentUserDto>>
{
    public async ValueTask<ErrorOr<CurrentUserDto>> Handle(GetCurrentUserQueryRequest request, CancellationToken cancellationToken)
    {
        var user = await userReadStore.GetActiveUserByIdentityId(request.IdentityId, cancellationToken);

        if (user is null)
            return UserFeatureErrors.NotFoundByIdentity(request.IdentityId);

        if (user.IsRoot)
            return new CurrentUserDto { User = user, EffectiveAccess = [] };

        var raw = new List<string>(user.DedicatedAccess);

        if (user.RoleId is { } roleId && await roleReadStore.GetRoleById(roleId, cancellationToken) is { } role)
            raw.AddRange(role.Accesses);

        var accesses = new List<Access>(raw.Count);

        foreach (var text in raw)
        {
            var parsed = Access.Parse(text);

            if (parsed.IsError)
                return parsed.Errors;

            accesses.Add(parsed.Value);
        }

        return new CurrentUserDto
        {
            User = user,
            EffectiveAccess =
            [
                .. Access.Merge(accesses)
                    .Select(a => (a.Resource, Text: a.ToString()))
                    .OrderBy(a => a.Resource, StringComparer.Ordinal)
                    .ThenBy(a => a.Text, StringComparer.Ordinal)
                    .Select(a => a.Text),
            ],
        };
    }
}
