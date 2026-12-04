using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenKoqis.Humans.Domain.Users;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapping of <see cref="User"/> to the database.
/// </summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder) => throw new NotImplementedException();
}
