using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenKoqis.Humans.Domain.Roles;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapping of <see cref="Role"/> to the database.
/// </summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder) => throw new NotImplementedException();
}
