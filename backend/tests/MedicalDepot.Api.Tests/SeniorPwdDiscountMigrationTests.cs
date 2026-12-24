using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>The AddSeniorPwdDiscount migration on a database that already has products and sales.</summary>
public class SeniorPwdDiscountMigrationTests
{
    private const string Before = "20261223093439_AddWalkInSales";

    [Fact]
    public async Task Existing_medicines_start_discounted_equipment_does_not_and_a_half_claim_is_refused()
    {
        await using var scratch = await SettingsRenameMigrationTests.ScratchDatabase.CreateAsync();
        var db = scratch.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Categories" ("Id","Name","Slug") VALUES ('00000000-0000-0000-0000-000000000001','C','c');
            INSERT INTO "Products" ("Id","Sku","Name","Slug","CategoryId","ProductType","Price","CostPrice","IsPrescriptionOnly","IsPublished","TracksExpiry","ReorderLevel","CreatedAt","UpdatedAt")
            VALUES (gen_random_uuid(),'MED','Medicine','medicine','00000000-0000-0000-0000-000000000001','Pharmacy',1,1,false,true,false,0,now(),now()),
                   (gen_random_uuid(),'DEV','Device','device','00000000-0000-0000-0000-000000000001','MedicalEquipment',1,1,false,true,false,0,now(),now());
            INSERT INTO "Sales" ("Id","Source","Status","SoldAt","SoldBy") VALUES (gen_random_uuid(),'WalkIn','Completed',now(),'test');
            """);

        await migrator.MigrateAsync();

        var flags = await db.Products.AsNoTracking().OrderBy(p => p.Sku).Select(p => p.SeniorPwdDiscount).ToListAsync();
        Assert.Equal([false, true], flags);
        Assert.Null((await db.Sales.AsNoTracking().SingleAsync()).DiscountType);

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE \"Sales\" SET \"DiscountType\" = 'Senior'"));
        Assert.Equal("CK_Sales_Discount", refused.ConstraintName);
    }
}
