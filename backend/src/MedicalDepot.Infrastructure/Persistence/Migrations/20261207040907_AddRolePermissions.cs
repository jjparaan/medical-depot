using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRolePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RolePermissions",
                columns: table => new
                {
                    RoleName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Permission = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => new { x.RoleName, x.Permission });
                });

            // Default grants, written once here and never re-added by the seeder (a role the SuperAdmin empties stays empty).
            // They reproduce the access the role-based policies gave before, except that System Config is no longer an Owner
            // module; SuperAdmin has no rows because it is granted every permission in code.
            migrationBuilder.InsertData(
                table: "RolePermissions",
                columns: new[] { "RoleName", "Permission" },
                values: new object[,]
                {
                    { "Owner", "dashboard" },
                    { "Owner", "products" },
                    { "Owner", "inquiries" },
                    { "Owner", "users" },
                    { "Staff", "products" },
                    { "Staff", "inquiries" },
                    { "Investor", "dashboard" },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RolePermissions");
        }
    }
}
