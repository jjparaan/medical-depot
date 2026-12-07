using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameSettingsToSnakeCase : Migration
    {
        // Built-in setting names used to be dotted PascalCase; they are now lowercase snake_case grouped by area prefix.
        // Each row is renamed in place (Id, Value, Remarks and ModifiedOn are kept) and only when it exists and the new
        // name is free, so the statement is idempotent and never trips the unique index on NormalizedName.
        // Custom rows are not in the list and are left alone.
        private const string Pairs = @"
    ('Inquiry.MaxQuantityPerLine', 'inquiry_max_quantity_per_line'),
    ('Inquiry.MaxPerMinutePerVisitor', 'inquiry_max_per_minute_per_visitor'),
    ('Dashboard.LowStockListSize', 'dashboard_low_stock_list_size'),
    ('Shop.PageSize', 'shop_page_size'),
    ('Admin.ProductsPageSize', 'admin_products_page_size'),
    ('Stock.HistoryRows', 'stock_history_rows'),
    ('Product.MaxRetailPrice', 'product_max_retail_price')";

        /// <summary>The SQL run by <see cref="Up"/>; public so a test can run it a second time to prove it is idempotent.</summary>
        public const string RenameSql = @"
UPDATE ""SystemSettings"" AS s
SET ""Name"" = m.new_name, ""NormalizedName"" = upper(m.new_name)
FROM (VALUES" + Pairs + @"
) AS m(old_name, new_name)
WHERE s.""NormalizedName"" = upper(m.old_name)
  AND NOT EXISTS (SELECT 1 FROM ""SystemSettings"" x WHERE x.""NormalizedName"" = upper(m.new_name));";

        private const string RevertSql = @"
UPDATE ""SystemSettings"" AS s
SET ""Name"" = m.old_name, ""NormalizedName"" = upper(m.old_name)
FROM (VALUES" + Pairs + @"
) AS m(old_name, new_name)
WHERE s.""NormalizedName"" = upper(m.new_name)
  AND NOT EXISTS (SELECT 1 FROM ""SystemSettings"" x WHERE x.""NormalizedName"" = upper(m.old_name));";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RenameSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RevertSql);
        }
    }
}
