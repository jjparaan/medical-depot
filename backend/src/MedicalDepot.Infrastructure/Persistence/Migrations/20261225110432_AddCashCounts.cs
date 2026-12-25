using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CashCounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Attempt = table.Column<int>(type: "integer", nullable: false),
                    Bills1000 = table.Column<int>(type: "integer", nullable: false),
                    Bills500 = table.Column<int>(type: "integer", nullable: false),
                    Bills200 = table.Column<int>(type: "integer", nullable: false),
                    Bills100 = table.Column<int>(type: "integer", nullable: false),
                    Bills50 = table.Column<int>(type: "integer", nullable: false),
                    Bills20 = table.Column<int>(type: "integer", nullable: false),
                    Coins = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    StartingCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashOut = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashOutReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CashSales = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Refunds = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CountedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashCounts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_Date",
                table: "CashCounts",
                column: "Date",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CashCounts");
        }
    }
}
