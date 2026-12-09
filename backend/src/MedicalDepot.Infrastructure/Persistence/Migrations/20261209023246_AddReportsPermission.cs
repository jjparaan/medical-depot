using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReportsPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Default grants for the new Reports module, written once (like AddRolePermissions) and never re-added by the
            // seeder, so a role the SuperAdmin empties stays empty. SuperAdmin has no rows: it is granted every permission in code.
            migrationBuilder.InsertData(
                table: "RolePermissions",
                columns: new[] { "RoleName", "Permission" },
                values: new object[,]
                {
                    { "Owner", "reports" },
                    { "Investor", "reports" },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "RoleName", "Permission" },
                keyValues: new object[,]
                {
                    { "Owner", "reports" },
                    { "Investor", "reports" },
                });
        }
    }
}
