using System.Collections.Frozen;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Application.Authorization;

/// <summary>
/// The resources owned by the Humans module: <see cref="UserResource"/>, <see cref="RoleResource"/> and
/// <see cref="IdentityResource"/>.
/// </summary>
public sealed class HumansResourceCatalog : IResourceCatalog
{
    public IReadOnlySet<Resource> All { get; } = new[]
    {
        UserResource.Definition,
        RoleResource.Definition,
        IdentityResource.Definition,
    }.ToFrozenSet();
}
