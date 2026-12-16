using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenKoqis.Demo.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261216181011_InitialDemo : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "demo");

        migrationBuilder.CreateTable(
            name: "bins",
            schema: "demo",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                latitude = table.Column<double>(type: "double precision", nullable: false),
                longitude = table.Column<double>(type: "double precision", nullable: false),
                fill_percent = table.Column<int>(type: "integer", nullable: true),
                distance_cm = table.Column<double>(type: "double precision", nullable: true),
                fill_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                smoke_raw = table.Column<int>(type: "integer", nullable: true),
                smoke_baseline = table.Column<int>(type: "integer", nullable: true),
                smoke_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                warmup_left_seconds = table.Column<long>(type: "bigint", nullable: true),
                uptime_seconds = table.Column<long>(type: "bigint", nullable: true),
                last_telemetry_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_bins", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "devices",
            schema: "demo",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                device_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_devices", x => x.id);
                table.ForeignKey(
                    name: "fk_devices_bins_bin_id",
                    column: x => x.bin_id,
                    principalSchema: "demo",
                    principalTable: "bins",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "telemetry_readings",
            schema: "demo",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                fill_percent = table.Column<int>(type: "integer", nullable: false),
                distance_cm = table.Column<double>(type: "double precision", nullable: false),
                fill_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                smoke_raw = table.Column<int>(type: "integer", nullable: false),
                smoke_baseline = table.Column<int>(type: "integer", nullable: false),
                smoke_state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                warmup_left_seconds = table.Column<long>(type: "bigint", nullable: false),
                uptime_seconds = table.Column<long>(type: "bigint", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telemetry_readings", x => x.id);
                table.ForeignKey(
                    name: "fk_telemetry_readings_bins_bin_id",
                    column: x => x.bin_id,
                    principalSchema: "demo",
                    principalTable: "bins",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_devices_bin_id",
            schema: "demo",
            table: "devices",
            column: "bin_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_devices_device_key",
            schema: "demo",
            table: "devices",
            column: "device_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_telemetry_readings_bin_id_received_at",
            schema: "demo",
            table: "telemetry_readings",
            columns: new[] { "bin_id", "received_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "devices",
            schema: "demo");

        migrationBuilder.DropTable(
            name: "telemetry_readings",
            schema: "demo");

        migrationBuilder.DropTable(
            name: "bins",
            schema: "demo");
    }
}
