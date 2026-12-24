using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSeniorPwdDiscount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DiscountIdNumber",
                table: "Sales",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountName",
                table: "Sales",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountType",
                table: "Sales",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumber",
                table: "Sales",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "SaleLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatRemoved",
                table: "SaleLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "SeniorPwdDiscount",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Medicines start on the list; equipment stays off until staff tick it.
            migrationBuilder.Sql("""UPDATE "Products" SET "SeniorPwdDiscount" = TRUE WHERE "ProductType" = 'Pharmacy';""");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sales_Discount",
                table: "Sales",
                sql: "(\"DiscountType\" IS NULL) = (\"DiscountName\" IS NULL) AND (\"DiscountType\" IS NULL) = (\"DiscountIdNumber\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Sales_Discount",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "DiscountIdNumber",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "DiscountName",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "DiscountType",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "InvoiceNumber",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "SaleLines");

            migrationBuilder.DropColumn(
                name: "VatRemoved",
                table: "SaleLines");

            migrationBuilder.DropColumn(
                name: "SeniorPwdDiscount",
                table: "Products");
        }
    }
}
