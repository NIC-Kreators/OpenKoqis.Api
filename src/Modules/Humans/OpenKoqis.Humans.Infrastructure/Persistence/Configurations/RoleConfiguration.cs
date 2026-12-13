using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapping of <see cref="Role"/> to the database.
/// </summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    private const string AccessesField = "_accesses";

    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.Name).IsRequired();

        builder.Property<HashSet<Access>>(AccessesField)
            .HasColumnName("accesses")
            .HasColumnType("text[]")
            .HasConversion(
                new ValueConverter<HashSet<Access>, string[]>(
                    accesses => StoredValues.ToColumn(accesses),
                    values => StoredValues.FromColumn(values)),
                StoredValues.AccessSetComparer)
            .IsRequired();

        builder.Property(r => r.CreatedBy);
        builder.Property(r => r.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(r => r.UpdatedAt).HasColumnType("timestamp with time zone");

        builder.Ignore(r => r.Accesses);
        builder.Ignore(r => r.RawAccesses);
    }
}
