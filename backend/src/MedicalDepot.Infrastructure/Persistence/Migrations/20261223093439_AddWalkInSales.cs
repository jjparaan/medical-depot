using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWalkInSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "InquiryId",
                table: "Sales",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "CustomerName",
                table: "Sales",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            // Every sale recorded before this migration came from an inquiry.
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "Sales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Inquiry");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_SoldAt_Id",
                table: "Sales",
                columns: new[] { "SoldAt", "Id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sales_InquiryId_Source",
                table: "Sales",
                sql: "(\"InquiryId\" IS NULL) = (\"Source\" <> 'Inquiry')");

            // Default grants for the new Record sales module, written once (like AddPurchasing) and never re-added by the
            // seeder, so a role the SuperAdmin empties stays empty. SuperAdmin has no rows: it is granted every permission in code.
            migrationBuilder.InsertData(
                table: "RolePermissions",
                columns: new[] { "RoleName", "Permission" },
                values: new object[,] { { "Owner", "record_sales" }, { "Staff", "record_sales" } });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Every role's grant goes: without the module the key means nothing.
            migrationBuilder.Sql("DELETE FROM \"RolePermissions\" WHERE \"Permission\" = 'record_sales';");

            migrationBuilder.DropIndex(
                name: "IX_Sales_SoldAt_Id",
                table: "Sales");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Sales_InquiryId_Source",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "CustomerName",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "Sales");

            // No default value on purpose: once a sale without an inquiry exists the old schema cannot hold it, so this fails
            // (and the whole step rolls back) instead of inventing an inquiry or deleting sales.
            migrationBuilder.AlterColumn<Guid>(
                name: "InquiryId",
                table: "Sales",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
