using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenKoqis.Humans.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialHumans : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "humans");

        migrationBuilder.CreateTable(
            name: "roles",
            schema: "humans",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                accesses = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_roles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "humans",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                login = table.Column<string>(type: "text", nullable: false),
                email = table.Column<string>(type: "text", nullable: true),
                phone_number = table.Column<string>(type: "text", nullable: true),
                identity_id = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                full_name = table.Column<string>(type: "text", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: true),
                location_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_root = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                dedicated_access = table.Column<string[]>(type: "text[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.ForeignKey(
                    name: "fk_users_roles_role_id",
                    column: x => x.role_id,
                    principalSchema: "humans",
                    principalTable: "roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_users_role_id",
            schema: "humans",
            table: "users",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ux_users_identity_id",
            schema: "humans",
            table: "users",
            column: "identity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_users_single_root",
            schema: "humans",
            table: "users",
            column: "is_root",
            unique: true,
            filter: "is_root");

        migrationBuilder.Sql(
            "CREATE UNIQUE INDEX ux_roles_name_ci ON humans.roles (lower(name));");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX humans.ux_roles_name_ci;");

        migrationBuilder.DropTable(
            name: "users",
            schema: "humans");

        migrationBuilder.DropTable(
            name: "roles",
            schema: "humans");
    }
}
