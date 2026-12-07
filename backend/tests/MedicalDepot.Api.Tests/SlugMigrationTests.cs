using MedicalDepot.Domain.Catalog;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>The RewriteProductSlugs migration removes SKUs from slugs that were generated as "name sku".</summary>
public class SlugMigrationTests
{
    [Fact]
    public async Task Existing_sku_bearing_slugs_are_rewritten_name_only_with_numeric_suffixes()
    {
        var admin = Environment.GetEnvironmentVariable("MD_TEST_PG")
            ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";
        var database = $"md_test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(admin))
        {
            await connection.OpenAsync();
            await new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection).ExecuteNonQueryAsync();
        }

        try
        {
            var connectionString = new NpgsqlConnectionStringBuilder(admin) { Database = database }.ToString();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
            await using var db = new AppDbContext(options);
            var migrator = db.GetService<IMigrator>();

            await migrator.MigrateAsync("20261204072529_AddInquiries");
            var categoryId = Guid.NewGuid();
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"Categories\" (\"Id\", \"Name\", \"Slug\") VALUES ({0}, 'Cat', 'cat')", categoryId);
            var older = Guid.NewGuid();
            var newer = Guid.NewGuid();
            var other = Guid.NewGuid();
            // Two products sharing a name (the second also already owns "twin-2" -> the rewrite must skip that), plus a unique one.
            await InsertProductAsync(db, older, "SKU-AAA", "Twin", "twin-sku-aaa", categoryId, "2026-01-01T00:00:00Z");
            await InsertProductAsync(db, newer, "SKU-BBB", "Twin", "twin-sku-bbb", categoryId, "2026-01-02T00:00:00Z");
            await InsertProductAsync(db, other, "ZED-1", "Twin 2", "twin-2-zed-1", categoryId, "2026-01-03T00:00:00Z");

            await migrator.MigrateAsync();

            var slugs = await db.Database
                .SqlQueryRaw<string>("SELECT \"Slug\" FROM \"Products\" ORDER BY \"CreatedAt\"")
                .ToListAsync();
            Assert.Equal(new[] { "twin", "twin-2", "twin-2-2" }, slugs);
            Assert.DoesNotContain(slugs, s => s.Contains("sku") || s.Contains("zed"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(admin);
            await connection.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", connection).ExecuteNonQueryAsync();
        }
    }

    private static Task InsertProductAsync(AppDbContext db, Guid id, string sku, string name, string slug, Guid categoryId, string createdAt) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Products" ("Id","Sku","Name","Slug","CategoryId","ProductType","Price","CostPrice","IsPrescriptionOnly","IsPublished","ReorderLevel","CreatedAt","UpdatedAt")
            VALUES ({0},{1},{2},{3},{4},'Pharmacy',1,1,false,true,0,{5}::timestamptz,{5}::timestamptz)
            """,
            id, sku, name, slug, categoryId, createdAt);
}
