using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalDepot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RewriteProductSlugs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Product slugs used to be built from "name sku", which leaked the SKU into every public URL.
            // Rewrite those slugs to the name-only scheme ("name", then "name-2", "name-3", ...), oldest product first.
            // Slugs are first parked on the (unique) product id so the rewrite can never trip the unique index.
            migrationBuilder.Sql(@"
DO $$
DECLARE
    r RECORD;
    base_slug text;
    candidate text;
    n integer;
BEGIN
    CREATE TEMP TABLE affected_products ON COMMIT DROP AS
    SELECT ""Id"", ""Name"", ""CreatedAt""
    FROM ""Products""
    WHERE trim(both '-' from regexp_replace(lower(btrim(""Sku"")), '[^a-z0-9]+', '-', 'g')) <> ''
      AND right(""Slug"", length(trim(both '-' from regexp_replace(lower(btrim(""Sku"")), '[^a-z0-9]+', '-', 'g'))))
          = trim(both '-' from regexp_replace(lower(btrim(""Sku"")), '[^a-z0-9]+', '-', 'g'));

    UPDATE ""Products"" SET ""Slug"" = ""Id""::text WHERE ""Id"" IN (SELECT ""Id"" FROM affected_products);

    FOR r IN SELECT * FROM affected_products ORDER BY ""CreatedAt"", ""Id"" LOOP
        base_slug := trim(both '-' from regexp_replace(lower(btrim(r.""Name"")), '[^a-z0-9]+', '-', 'g'));
        IF base_slug = '' THEN base_slug := 'product'; END IF;
        candidate := base_slug;
        n := 2;
        WHILE EXISTS (SELECT 1 FROM ""Products"" WHERE ""Slug"" = candidate AND ""Id"" <> r.""Id"") LOOP
            candidate := base_slug || '-' || n;
            n := n + 1;
        END LOOP;
        UPDATE ""Products"" SET ""Slug"" = candidate WHERE ""Id"" = r.""Id"";
    END LOOP;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data-only migration: the old SKU-bearing slugs are intentionally not restored.
        }
    }
}
