using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapping of <see cref="User"/> to the database.
/// </summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    private const string DedicatedAccessField = "_dedicatedAccess";

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.Login)
            .HasColumnName("login")
            .HasConversion(
                login => login.Value,
                raw => StoredValues.Read(Login.Parse(raw), "login", raw))
            .IsRequired();

        builder.Property(u => u.Email)
            .HasColumnName("email")
            .HasConversion(
                email => email!.Value,
                raw => StoredValues.Read(Email.Parse(raw), "email", raw));

        builder.Property(u => u.PhoneNumber)
            .HasColumnName("phone_number")
            .HasConversion(
                phoneNumber => phoneNumber!.Value,
                raw => StoredValues.Read(PhoneNumber.Parse(raw), "phone_number", raw));

        builder.Property(u => u.IdentityId).HasMaxLength(2048).IsRequired();

        builder.Property(u => u.Name)
            .HasColumnName("full_name")
            .HasConversion(
                name => name.FullName,
                raw => StoredValues.Read(HumanName.Parse(raw), "full_name", raw))
            .IsRequired();

        builder.Property(u => u.RoleId);
        builder.Property(u => u.LocationId);
        builder.Property(u => u.IsRoot);

        builder.Property<HashSet<Access>>(DedicatedAccessField)
            .HasColumnName("dedicated_access")
            .HasColumnType("text[]")
            .HasConversion(
                new ValueConverter<HashSet<Access>, string[]>(
                    accesses => StoredValues.ToColumn(accesses),
                    values => StoredValues.FromColumn(values)),
                StoredValues.AccessSetComparer)
            .IsRequired();

        builder.Property(u => u.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(u => u.UpdatedAt).HasColumnType("timestamp with time zone");
        builder.Property(u => u.DeletedAt).HasColumnType("timestamp with time zone");

        builder.Ignore(u => u.DedicatedAccess);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(u => u.RoleId)
            .HasConstraintName(HumansConstraints.UsersRoleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(u => u.IdentityId)
            .IsUnique()
            .HasDatabaseName(HumansConstraints.UsersIdentityId);

        builder.HasIndex(u => u.IsRoot)
            .IsUnique()
            .HasFilter("is_root")
            .HasDatabaseName(HumansConstraints.UsersSingleRoot);
    }
}
