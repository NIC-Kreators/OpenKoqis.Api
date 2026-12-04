using Microsoft.EntityFrameworkCore;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// EF Core context of the Humans module; owns the <see cref="Schema"/> schema.
/// </summary>
internal sealed class HumansDbContext(DbContextOptions<HumansDbContext> options) : DbContext(options)
{
    public const string Schema = "humans";

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HumansDbContext).Assembly);
    }
}
