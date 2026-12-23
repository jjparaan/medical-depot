using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>The AddWalkInSales migration on a database that already has sales.</summary>
public class WalkInSalesMigrationTests
{
    private const string Before = "20261223064319_AddPurchasing";

    [Fact]
    public async Task Existing_sales_become_inquiry_sales_and_going_back_is_refused_once_a_walk_in_sale_exists()
    {
        await using var scratch = await SettingsRenameMigrationTests.ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        var inquiryId = Guid.NewGuid();
        var saleId = Guid.NewGuid();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Inquiries" ("Id","CustomerName","Phone","Status","CreatedAt") VALUES ({0},'Maria','0917','Closed',now());
            INSERT INTO "Sales" ("Id","InquiryId","Status","SoldAt","SoldBy") VALUES ({1},{0},'Completed',now(),'test');
            """, inquiryId, saleId);

        await migrator.MigrateAsync();

        var sale = await db.Sales.AsNoTracking().SingleAsync();
        Assert.Equal((saleId, inquiryId, SaleSource.Inquiry, null), (sale.Id, sale.InquiryId, sale.Source, sale.CustomerName));

        // Down and up again while every sale has an inquiry; the grants are written exactly once.
        await migrator.MigrateAsync(Before);
        Assert.False(await db.RolePermissions.AnyAsync(r => r.Permission == "record_sales"));
        await migrator.MigrateAsync();
        Assert.Equal(["Owner", "Staff"],
            await db.RolePermissions.Where(r => r.Permission == "record_sales").Select(r => r.RoleName).OrderBy(r => r).ToListAsync());

        // Sales without an inquiry are not limited by the one-completed-sale-per-inquiry index.
        for (var i = 0; i < 2; i++)
            db.Sales.Add(new Sale { Source = SaleSource.WalkIn, SoldAt = DateTimeOffset.UtcNow, SoldBy = "test" });
        await db.SaveChangesAsync();

        // The database refuses a source that disagrees with the inquiry, both ways round.
        foreach (var sql in new[]
        {
            "UPDATE \"Sales\" SET \"Source\" = 'Inquiry' WHERE \"InquiryId\" IS NULL",
            "UPDATE \"Sales\" SET \"Source\" = 'Phone' WHERE \"InquiryId\" IS NOT NULL",
        })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Equal("CK_Sales_InquiryId_Source", refused.ConstraintName);
        }

        await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Before));
        Assert.Equal(3, await db.Sales.CountAsync()); // rolled back, nothing lost
    }
}
