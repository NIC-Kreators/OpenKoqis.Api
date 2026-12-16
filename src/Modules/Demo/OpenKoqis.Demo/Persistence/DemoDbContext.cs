using Microsoft.EntityFrameworkCore;

namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoDbContext(DbContextOptions<DemoDbContext> options) : DbContext(options)
{
    public const string Schema = "demo";

    public DbSet<DemoBin> Bins => Set<DemoBin>();

    public DbSet<DemoDevice> Devices => Set<DemoDevice>();

    public DbSet<DemoTelemetryReading> TelemetryReadings => Set<DemoTelemetryReading>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<DemoBin>(entity =>
        {
            entity.ToTable("bins");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(300).IsRequired();
            entity.Property(x => x.FillState).HasMaxLength(32);
            entity.Property(x => x.SmokeState).HasMaxLength(32);

            entity.HasOne(x => x.Device)
                .WithOne(x => x.Bin)
                .HasForeignKey<DemoDevice>(x => x.BinId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(x => x.TelemetryHistory)
                .WithOne(x => x.Bin)
                .HasForeignKey(x => x.BinId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DemoDevice>(entity =>
        {
            entity.ToTable("devices");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.DeviceKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();

            entity.HasIndex(x => x.DeviceKey).IsUnique();
            entity.HasIndex(x => x.BinId).IsUnique();
        });

        modelBuilder.Entity<DemoTelemetryReading>(entity =>
        {
            entity.ToTable("telemetry_readings");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.FillState).HasMaxLength(32).IsRequired();
            entity.Property(x => x.SmokeState).HasMaxLength(32).IsRequired();

            entity.HasIndex(x => new { x.BinId, x.ReceivedAt });
        });
    }
}
