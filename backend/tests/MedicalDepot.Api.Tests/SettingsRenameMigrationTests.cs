using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;
using MedicalDepot.Infrastructure.Persistence;
using MedicalDepot.Infrastructure.Persistence.Migrations;
using MedicalDepot.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>The RenameSettingsToSnakeCase migration renames the built-in setting rows in place.</summary>
public class SettingsRenameMigrationTests
{
    private const string BeforeRename = "20261207030806_AddSystemSettings";

    private static readonly string[] OldNames =
    [
        "Inquiry.MaxQuantityPerLine", "Inquiry.MaxPerMinutePerVisitor", "Dashboard.LowStockListSize", "Shop.PageSize",
        "Admin.ProductsPageSize", "Stock.HistoryRows", "Product.MaxRetailPrice",
    ];

    private sealed record Row(Guid Id, string Name, string NormalizedName, string Value, string? Remarks, DateTimeOffset ModifiedOn);

    [Fact]
    public async Task Old_built_in_rows_are_renamed_in_place_keeping_their_data_and_the_migration_is_idempotent()
    {
        await using var scratch = await ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeRename);

        var modified = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var shop = Guid.NewGuid();
        var stock = Guid.NewGuid();
        var custom = Guid.NewGuid();
        var retired = Guid.NewGuid();
        // Only some built-ins exist (the rest are skipped, not created); values and remarks are customised.
        await InsertAsync(db, shop, "Shop.PageSize", "24", "tuned by the owner", modified);
        await InsertAsync(db, stock, "stock.historyrows", "50", null, modified); // any stored case is matched
        await InsertAsync(db, custom, "Custom.Thing", "keep me", "custom remarks", modified);
        await InsertAsync(db, retired, "Catalog.DefaultPageSize", "7", null, modified);

        await migrator.MigrateAsync();

        var after = await RowsAsync(db);
        Assert.Equal(4, after.Count);
        var shopRow = after.Single(r => r.Id == shop);
        Assert.Equal(("shop_page_size", "SHOP_PAGE_SIZE", "24", "tuned by the owner", modified),
            (shopRow.Name, shopRow.NormalizedName, shopRow.Value, shopRow.Remarks, shopRow.ModifiedOn));
        var stockRow = after.Single(r => r.Id == stock);
        Assert.Equal(("stock_history_rows", "STOCK_HISTORY_ROWS", "50", null, modified),
            (stockRow.Name, stockRow.NormalizedName, stockRow.Value, stockRow.Remarks, stockRow.ModifiedOn));
        Assert.Equal("Custom.Thing", after.Single(r => r.Id == custom).Name);
        Assert.Equal("CUSTOM.THING", after.Single(r => r.Id == custom).NormalizedName);
        Assert.Equal("Catalog.DefaultPageSize", after.Single(r => r.Id == retired).Name);
        Assert.DoesNotContain(after, r => OldNames.Contains(r.Name));

        // Running the same statement again changes nothing.
        await db.Database.ExecuteSqlRawAsync(RenameSettingsToSnakeCase.RenameSql);
        Assert.Equal(after, await RowsAsync(db));
    }

    [Fact]
    public async Task All_seven_built_ins_map_to_their_registry_names()
    {
        await using var scratch = await ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeRename);
        foreach (var old in OldNames)
            await InsertAsync(db, Guid.NewGuid(), old, "1", null, DateTimeOffset.UtcNow);

        await migrator.MigrateAsync();

        var names = (await RowsAsync(db)).Select(r => r.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        // Settings added after the rename (report_range_days, the expiry ones, the notification one, the store ones, the cash count one) are seeded at startup, not by this migration.
        var addedLater = new[]
        {
            SettingNames.ReportRangeDays, SettingNames.ExpiryAlertDays, SettingNames.DashboardExpiryListSize,
            SettingNames.NotificationReadRetentionHours,
            SettingNames.StoreVatRegistered, SettingNames.StoreName, SettingNames.StoreAddress, SettingNames.StoreTin,
            SettingNames.CashCountStartingCash,
        };
        var renamed = SettingDefinitions.All.Select(d => d.Name).Where(n => !addedLater.Contains(n));
        Assert.Equal(renamed.OrderBy(n => n, StringComparer.Ordinal), names);
    }

    [Fact]
    public async Task A_row_is_left_alone_when_the_new_name_already_exists()
    {
        await using var scratch = await ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeRename);
        var old = Guid.NewGuid();
        var current = Guid.NewGuid();
        await InsertAsync(db, old, "Shop.PageSize", "5", null, DateTimeOffset.UtcNow);
        await InsertAsync(db, current, "shop_page_size", "9", null, DateTimeOffset.UtcNow);

        await migrator.MigrateAsync(); // must not violate the unique index

        var rows = await RowsAsync(db);
        Assert.Equal("Shop.PageSize", rows.Single(r => r.Id == old).Name);
        Assert.Equal("shop_page_size", rows.Single(r => r.Id == current).Name);
    }

    private static Task InsertAsync(AppDbContext db, Guid id, string name, string value, string? remarks, DateTimeOffset modifiedOn) =>
        db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "SystemSettings" ("Id","Name","NormalizedName","Value","Remarks","ModifiedOn")
            VALUES ({0},{1},{2},{3},{4},{5})
            """,
            id, name, name.ToUpperInvariant(), value, remarks!, modifiedOn);

    private static async Task<List<Row>> RowsAsync(AppDbContext db) =>
        await db.SystemSettings.AsNoTracking().OrderBy(s => s.Id)
            .Select(s => new Row(s.Id, s.Name, s.NormalizedName, s.Value, s.Remarks, s.ModifiedOn))
            .ToListAsync();

    internal sealed class ScratchDatabase : IAsyncDisposable
    {
        private readonly string _admin;
        private readonly string _database;
        public AppDbContext Db { get; }

        private ScratchDatabase(string admin, string database, AppDbContext db)
        {
            _admin = admin;
            _database = database;
            Db = db;
        }

        public static async Task<ScratchDatabase> CreateAsync()
        {
            var admin = Environment.GetEnvironmentVariable("MD_TEST_PG")
                ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";
            var database = $"md_test_{Guid.NewGuid():N}";
            await using (var connection = new NpgsqlConnection(admin))
            {
                await connection.OpenAsync();
                await new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection).ExecuteNonQueryAsync();
            }
            var connectionString = new NpgsqlConnectionStringBuilder(admin) { Database = database }.ToString();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
            return new ScratchDatabase(admin, database, new AppDbContext(options));
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(_admin);
            await connection.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", connection).ExecuteNonQueryAsync();
        }
    }
}

public class SettingsSeedingAfterRenameTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed record Snapshot(Guid Id, string Name, string Value);

    private Task<List<Snapshot>> SnapshotAsync() =>
        factory.WithDbAsync(db => db.SystemSettings.AsNoTracking().OrderBy(s => s.NormalizedName)
            .Select(s => new Snapshot(s.Id, s.Name, s.Value)).ToListAsync());

    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        await SystemSettingsSeeder.SeedAsync(scope.ServiceProvider, factory.Services.GetRequiredService<IConfiguration>());
    }

    [Fact]
    public async Task Seeding_a_database_that_already_has_snake_case_rows_changes_nothing()
    {
        _ = factory.Server;
        var before = await SnapshotAsync();
        Assert.All(SettingDefinitions.All, d => Assert.Contains(before, s => s.Name == d.Name));

        await SeedAsync();
        await SeedAsync();

        var after = await SnapshotAsync();
        Assert.Equal(before, after);
        Assert.DoesNotContain(after, s => s.Name.Contains('.')); // no dotted (old-style) name is ever resurrected
    }

    [Fact]
    public async Task A_legacy_database_is_renamed_by_the_migration_and_the_seeder_then_adds_no_duplicate()
    {
        _ = factory.Server;
        var before = await SnapshotAsync();
        var shop = before.Single(s => s.Name == SettingNames.ShopPageSize);
        // Put the row back the way an older build left it, then apply the migration's rename.
        await factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "UPDATE \"SystemSettings\" SET \"Name\" = 'Shop.PageSize', \"NormalizedName\" = 'SHOP.PAGESIZE' WHERE \"Id\" = {0}", shop.Id));
        await factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(RenameSettingsToSnakeCase.RenameSql));

        await SeedAsync();

        Assert.Equal(before, await SnapshotAsync());
    }
}
