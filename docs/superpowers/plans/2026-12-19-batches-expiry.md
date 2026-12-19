# Batches, Expiry Alerts and Notification Bell Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Track stock by batch (lot number and expiry date) for products that expire, sell the soonest-expiring stock first, flag expired and expiring-soon batches on the dashboard, and add a notification bell to the admin top bar.

**Architecture:** The stock ledger stays the source of truth. A new `StockBatch` table and a nullable `StockMovement.BatchId` add a "which batch" dimension for products that opt in (`Product.TracksExpiry`). Sales allocate across batches soonest-expiry-first and record the allocation so a void returns stock to the same batches. Dashboard figures, the Products filter and a new `GET /api/notifications` endpoint share one `ExpiryRules` helper, so "expired" and "expiring soon" mean the same everywhere. The frontend adds batch UI to the stock panel, expiry cards to the dashboard, filters to the Products page and a `notifications` feature slice for the bell.

**Tech Stack:** ASP.NET Core .NET 10 (Clean Architecture), EF Core + PostgreSQL, xUnit (`MedicalDepot.Api.Tests` use a real Postgres, one database per test class), React 19 + TypeScript + Vite, TanStack Query, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-19-batches-expiry-design.md` (decision numbers below, such as "D6", refer to it).

## Global Constraints

- **No push, no merge.** Work on branch `feature/batches-expiry`. Commit after each task (the user asked for commits per piece of work; never push or merge).
- **Commit trailer** on every commit: `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- **Dates are Philippine time.** "Today" is `PhilippineTime.DateOf(clock.GetUtcNow())` (`MedicalDepot.Application.Reports`). A batch is expired from the day after its expiry date (sellable on the expiry date itself) (D10, D15).
- **Lot numbers:** trimmed, 1 to 50 characters, unique per product ignoring case (`StockBatch.LotKey` = trimmed, upper-invariant). The reserved opening lot is `OPENING`.
- **Expiry date on receiving:** today or later, at most 20 years ahead. On batch edit a past date is allowed (D4, D8).
- **Settings:** `expiry_alert_days` default `90`, range 1 to 730; `dashboard_expiry_list_size` default `10`, range 1 to 100. Total built-in settings become 10.
- **No new permission.** Batches, the Products filter and write-off use `products`. The bell uses `products` and `inquiries`. Every `/api/admin` route must require exactly one module permission (the RBAC matrix test), so the notifications route is `GET /api/notifications` (any signed-in user).
- **Audit rule:** every write use case takes `IAuditLog` and records an entry; every new write route is added to `AuditWriteRouteGuardTests.ExpectedWriteRoutes`, every new admin route to `RbacMatrixTests.ExpectedAdminRoutes`.
- **Stock on hand, low stock and the shop keep counting every unit** until expired stock is written off (D18). Do not change them.
- **Running tests.** Stop the dev API preview before `dotnet build` or `dotnet test` of the Api (it locks the dlls). Api tests flake when the machine is loaded or tests run in parallel: run one class at a time with `--filter`, and run the full backend serially (`dotnet test --no-build -- xUnit.ParallelizeTestCollections=false`) only in the last task. Frontend: `cd frontend && npx tsc -b && npx eslint src && npx vitest run <path>`.
- **Style:** comments say why, not what; keep files focused; follow the existing patterns (use cases are classes with `ExecuteAsync` returning `Result<T>`, endpoints are thin).

## File Structure

Backend (new): `Domain/Inventory/StockBatch.cs`, `Application/Inventory/{ExpiryRules,BatchAllocator,ListBatches,UpdateBatch}.cs`, `Application/Notifications/GetNotifications.cs`, `Api/Endpoints/NotificationEndpoints.cs`, an EF migration `AddStockBatches`.
Backend (changed): `Domain/{Inventory/StockMovement,Sales/Sale,Catalog/Product,Settings/SettingDefinitions}.cs`, `Application/Abstractions/IAppDbContext.cs`, `Application/Inventory/{StockLedger,RecordStockMovement,ListStockMovements}.cs`, `Application/Catalog/{ProductRules,AdminProductDto,CreateProduct,UpdateProduct,ListProducts}.cs`, `Application/Sales/{RecordSale,VoidSale}.cs`, `Application/Dashboard/GetDashboardSummary.cs`, `Application/DependencyInjection.cs`, `Infrastructure/Persistence/AppDbContext.cs`, `Infrastructure/Seeding/DemoDataSeeder.cs`, `Api/Endpoints/{StockEndpoints,AdminCatalogEndpoints}.cs`, `Api/Program.cs`.
Frontend (new): `features/notifications/{api.ts,types.ts,NotificationBell.tsx,NotificationBell.test.tsx,index.ts}`, `features/products/BatchesTable.tsx` (+ test).
Frontend (changed): `features/products/{types,api,StockPanel,ProductFormPage,ProductsPage}.ts(x)` and their tests, `features/dashboard/{types,DashboardPage}.tsx` and test, `app/layouts/AdminLayout.tsx`, `shared/test/{fixtures,auth}.ts`, `shared/styles/global.css`.
Docs: `README.md`, `docs/architecture/{backend,frontend}.md`, `docs/testing/phase1-manual-test-plan.md`.

---

### Task 1: Domain model, persistence, settings and migration

**Files:**
- Create: `backend/src/MedicalDepot.Domain/Inventory/StockBatch.cs`
- Modify: `backend/src/MedicalDepot.Domain/Inventory/StockMovement.cs`, `backend/src/MedicalDepot.Domain/Sales/Sale.cs`, `backend/src/MedicalDepot.Domain/Catalog/Product.cs`, `backend/src/MedicalDepot.Domain/Settings/SettingDefinitions.cs`
- Modify: `backend/src/MedicalDepot.Application/Abstractions/IAppDbContext.cs`, `backend/src/MedicalDepot.Infrastructure/Persistence/AppDbContext.cs`
- Create (generated): `backend/src/MedicalDepot.Infrastructure/Persistence/Migrations/<timestamp>_AddStockBatches.cs` (+ Designer, snapshot update)
- Test: `backend/tests/MedicalDepot.Api.Tests/SystemSettingsTests.cs`, `backend/tests/MedicalDepot.Api.Tests/SettingsRenameMigrationTests.cs`, create `backend/tests/MedicalDepot.Api.Tests/ExpirySettingsTests.cs`

**Interfaces:**
- Produces: `StockBatch { Id, ProductId, LotNumber, LotKey, ExpiryDate (DateOnly?), CreatedAt }`, `StockBatch.OpeningLot = "OPENING"`, `StockBatch.KeyOf(string lot)`; `StockMovement.BatchId (Guid?)`, `StockMovement.Batch`; `SaleLineAllocation { Id, SaleLineId, BatchId, Quantity }`, `SaleLine.Allocations`; `Product.TracksExpiry`; `SettingNames.ExpiryAlertDays`, `SettingNames.DashboardExpiryListSize`; `IAppDbContext.StockBatches`, `IAppDbContext.SaleLineAllocations`.

- [ ] **Step 1: Write the failing tests**

In `SystemSettingsTests.cs` change `Assert.Equal(8, SettingDefinitions.All.Count);` to `10`, and add to `The_built_in_defaults_are_the_documented_ones`:

```csharp
        Assert.Equal(("90", 1m, 730m), defaults["expiry_alert_days"]);
        Assert.Equal(("10", 1m, 100m), defaults["dashboard_expiry_list_size"]);
```

In `SettingsRenameMigrationTests.cs` replace the `renamed` line so both new settings (seeded at startup, not by the rename migration) are excluded:

```csharp
        // Settings added after the rename (report_range_days, the expiry ones) are seeded at startup, not by this migration.
        var addedLater = new[] { SettingNames.ReportRangeDays, SettingNames.ExpiryAlertDays, SettingNames.DashboardExpiryListSize };
        var renamed = SettingDefinitions.All.Select(d => d.Name).Where(n => !addedLater.Contains(n));
```

Create `ExpirySettingsTests.cs`:

```csharp
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Tests;

/// <summary>The two expiry settings: their ranges are enforced by the shared normaliser.</summary>
public class ExpirySettingsTests
{
    [Theory]
    [InlineData("expiry_alert_days", "0", false)]
    [InlineData("expiry_alert_days", "1", true)]
    [InlineData("expiry_alert_days", "730", true)]
    [InlineData("expiry_alert_days", "731", false)]
    [InlineData("expiry_alert_days", "abc", false)]
    [InlineData("dashboard_expiry_list_size", "0", false)]
    [InlineData("dashboard_expiry_list_size", "100", true)]
    [InlineData("dashboard_expiry_list_size", "101", false)]
    public void Values_outside_the_range_are_rejected(string name, string value, bool valid)
    {
        var definition = SettingDefinitions.Find(name)!;

        Assert.Equal(valid, definition.TryNormalize(value, out _, out var error));
        Assert.Equal(valid, error is null);
    }
}
```

- [ ] **Step 2: Run to verify failure**

Run: `cd backend && dotnet test tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~ExpirySettingsTests|FullyQualifiedName~SystemSettingsTests"`
Expected: build FAIL (`SettingNames.ExpiryAlertDays` missing), then after Step 3 the tests PASS.

- [ ] **Step 3: Domain classes**

`StockBatch.cs`:

```csharp
namespace MedicalDepot.Domain.Inventory;

/// <summary>
/// A lot of one product with its expiry date. A batch's balance is the sum of the movements that point at it; the batches of a
/// tracked product add up to its stock on hand. A batch is never deleted: it is history once it has movements.
/// </summary>
public class StockBatch
{
    /// <summary>The lot given to stock that was already on hand when expiry tracking was turned on (it has no expiry date).</summary>
    public const string OpeningLot = "OPENING";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public string LotNumber { get; set; } = "";

    /// <summary>The lot number trimmed and upper-cased: the unique key per product, so "a1" and "A1 " are one lot.</summary>
    public string LotKey { get; set; } = "";

    /// <summary>A calendar date (Philippine time); null only for an opening batch nobody has dated yet.</summary>
    public DateOnly? ExpiryDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static string KeyOf(string lotNumber) => lotNumber.Trim().ToUpperInvariant();
}
```

`StockMovement.cs`: add after `Product`:

```csharp
    /// <summary>The batch the movement belongs to; set for every movement of a product that tracks expiry, null otherwise.</summary>
    public Guid? BatchId { get; set; }
    public StockBatch? Batch { get; set; }
```

`Sale.cs`: add to `SaleLine`:

```csharp
    /// <summary>Which batches the line took its stock from (empty for a product that does not track expiry).</summary>
    public List<SaleLineAllocation> Allocations { get; set; } = [];
```

and below the class:

```csharp
/// <summary>Units of one sale line taken from one batch, so a void can return them to the same batch.</summary>
public class SaleLineAllocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleLineId { get; set; }
    public Guid BatchId { get; set; }
    public int Quantity { get; set; }
}
```

`Product.cs`: add `public bool TracksExpiry { get; set; }` after `IsPublished`.

`SettingDefinitions.cs`: add constants `public const string ExpiryAlertDays = "expiry_alert_days";` and `public const string DashboardExpiryListSize = "dashboard_expiry_list_size";` to `SettingNames`, and append to `All`:

```csharp
        new(SettingNames.ExpiryAlertDays, "90", SettingKind.Integer, 1, 730,
            "Batches expiring within this many days are flagged as expiring soon."),
        new(SettingNames.DashboardExpiryListSize, "10", SettingKind.Integer, 1, 100,
            "How many expiring or expired batches the dashboard lists."),
```

- [ ] **Step 4: EF mapping**

`IAppDbContext.cs`: add `DbSet<StockBatch> StockBatches { get; }` and `DbSet<SaleLineAllocation> SaleLineAllocations { get; }`.

`AppDbContext.cs`: add the two `DbSet` properties in the same style as the others (`public DbSet<StockBatch> StockBatches => Set<StockBatch>();`), then in `OnModelCreating`:

```csharp
        builder.Entity<StockBatch>(e =>
        {
            e.Property(b => b.LotNumber).HasMaxLength(50).IsRequired();
            e.Property(b => b.LotKey).HasMaxLength(50).IsRequired();
            e.Property(b => b.ExpiryDate).HasColumnType("date");
            e.HasIndex(b => new { b.ProductId, b.LotKey }).IsUnique();
            e.HasIndex(b => b.ExpiryDate);
            e.HasOne<Product>().WithMany().HasForeignKey(b => b.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SaleLineAllocation>(e =>
        {
            e.HasIndex(a => a.SaleLineId);
            e.HasOne<SaleLine>().WithMany(l => l.Allocations).HasForeignKey(a => a.SaleLineId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<StockBatch>().WithMany().HasForeignKey(a => a.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
```

and inside the existing `builder.Entity<StockMovement>` block add:

```csharp
            e.HasIndex(m => m.BatchId);
            e.HasOne(m => m.Batch).WithMany().HasForeignKey(m => m.BatchId).OnDelete(DeleteBehavior.Restrict);
```

- [ ] **Step 5: Migration**

Run from the repo root:
`dotnet ef migrations add AddStockBatches --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`
then `dotnet ef migrations has-pending-model-changes --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`.
Expected: the migration adds `StockBatches`, `SaleLineAllocations`, `Products.TracksExpiry` (default false) and `StockMovements.BatchId`; the second command prints "No changes have been made to the model since the last migration."

- [ ] **Step 6: Run tests and commit**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~ExpirySettingsTests|FullyQualifiedName~SystemSettingsTests|FullyQualifiedName~SettingsRenameMigrationTests|FullyQualifiedName~DatabaseTests"`
Expected: PASS.

```bash
git add backend && git commit -m "feat(stock): batch tables, tracks-expiry flag and expiry settings" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 2: The `TracksExpiry` product flag and the opening batch

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Catalog/ProductRules.cs`, `AdminProductDto.cs`, `UpdateProduct.cs`, `backend/src/MedicalDepot.Application/Inventory/StockLedger.cs`, `backend/src/MedicalDepot.Api/Endpoints/AdminCatalogEndpoints.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/AuditCatalogSettingsTests.cs` only if it constructs `AdminProductDto` positionally (the compiler will say)
- Create: `backend/tests/MedicalDepot.Api.Tests/BatchSupport.cs`, `backend/tests/MedicalDepot.Api.Tests/TracksExpiryTests.cs`

**Interfaces:**
- Consumes: `StockBatch`, `StockMovement.BatchId`, `IAppDbContext.StockBatches` (Task 1).
- Produces: `ProductRequest.TracksExpiry` (last positional parameter, default false); `AdminProductDto.TracksExpiry` (last positional parameter); `StockLedger.Entry(..., Guid? batchId = null)`; `StockLedger.GetOrCreateOpeningAsync(IAppDbContext db, Guid productId, DateTimeOffset at) : Task<StockBatch>`; `UpdateProduct.ExecuteAsync(Guid id, ProductRequest request, CurrentUser user)`; test helper `BatchSupport`.

- [ ] **Step 1: Test helper and failing tests**

`BatchSupport.cs` (shared by Tasks 2 to 5):

```csharp
using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>Arranging tracked products, batches and sales through the public API, for the batch and expiry tests.</summary>
internal static class BatchSupport
{
    public static DateOnly Today => PhilippineTime.DateOf(DateTimeOffset.UtcNow);

    public static string StockUrl(Guid productId) => $"/api/admin/products/{productId}/stock-movements";
    public static string BatchesUrl(Guid productId) => $"/api/admin/products/{productId}/batches";

    /// <summary>A published product (price 5.50, cost 3.25) that tracks expiry, with no stock.</summary>
    public static async Task<AdminProductDto> TrackedProductAsync(HttpClient staff, bool tracks = true)
    {
        var category = await TestData.CreateCategoryAsync(staff);
        return await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            Name = $"Tracked {Guid.NewGuid():N}"[..30],
            TracksExpiry = tracks,
        });
    }

    public static Task<HttpResponseMessage> ReceiveAsync(HttpClient staff, Guid productId, int quantity, string lot, DateOnly expiry) =>
        staff.PostJsonAsync(StockUrl(productId), new StockMovementRequest(quantity, StockReason.Received, null, LotNumber: lot, ExpiryDate: expiry));

    public static async Task<List<BatchDto>> BatchesAsync(HttpClient staff, Guid productId) =>
        await (await staff.GetAsync(BatchesUrl(productId))).ReadAsAsync<List<BatchDto>>();

    /// <summary>Gives a batch a (possibly past) expiry date through the edit endpoint, which allows past dates.</summary>
    public static async Task SetExpiryAsync(HttpClient staff, Guid productId, BatchDto batch, DateOnly expiry)
    {
        var response = await staff.PutJsonAsync($"{BatchesUrl(productId)}/{batch.Id}", new BatchRequest(batch.LotNumber, expiry));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>A public inquiry asking for <paramref name="asked"/> of an existing product; returns the inquiry and item ids.</summary>
    public static async Task<(Guid InquiryId, Guid ItemId)> InquiryForAsync(ApiFactory factory, Guid productId, int asked)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries",
            new CreateInquiryRequest("Maria Santos", "0917 123 4567", null, null, [new InquiryItemRequest(productId, asked)]));
        response.EnsureSuccessStatusCode();
        var created = await response.ReadAsAsync<InquiryCreatedDto>();
        var item = await factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == created.Id).SelectMany(i => i.Items).SingleAsync());
        return (created.Id, item.Id);
    }

    public static Task<HttpResponseMessage> SellAsync(HttpClient staff, Guid inquiryId, Guid itemId, int quantity) =>
        staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(itemId, quantity, 6.00m)]));

    /// <summary>Each batch's balance straight from the ledger, by lot number.</summary>
    public static Task<Dictionary<string, int>> BalancesAsync(ApiFactory factory, Guid productId) =>
        factory.WithDbAsync(async db =>
        {
            var batches = await db.StockBatches.Where(b => b.ProductId == productId).ToListAsync();
            var result = new Dictionary<string, int>();
            foreach (var batch in batches)
                result[batch.LotNumber] = await db.StockMovements.Where(m => m.BatchId == batch.Id).SumAsync(m => (int?)m.QuantityChange) ?? 0;
            return result;
        });
}
```

`TracksExpiryTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class TracksExpiryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static ProductRequest AsRequest(AdminProductDto p, bool tracks) => new(
        p.Sku, p.Name, p.GenericName, p.Manufacturer, p.Description, p.CategoryId, p.ProductType, p.Price, p.CostPrice,
        p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel, tracks);

    [Fact]
    public async Task A_product_does_not_track_expiry_unless_asked()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var plain = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var tracked = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { TracksExpiry = true });

        Assert.False(plain.TracksExpiry);
        Assert.True(tracked.TracksExpiry);
    }

    [Fact]
    public async Task Turning_tracking_on_moves_the_stock_on_hand_into_an_opening_batch_without_changing_it()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 12);

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<AdminProductDto>();
        Assert.True(updated.TracksExpiry);
        Assert.Equal(12, updated.StockOnHand);
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        Assert.Equal("OPENING", batch.LotNumber);
        Assert.Null(batch.ExpiryDate);
        Assert.Equal(12, batch.Quantity);
        Assert.Equal(BatchStatus.Ok, batch.Status);
    }

    [Fact]
    public async Task Turning_tracking_on_with_no_stock_creates_no_batch()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);

        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, true));

        Assert.Empty(await BatchSupport.BatchesAsync(staff, product.Id));
    }

    [Fact]
    public async Task Turning_tracking_off_is_refused_while_a_batch_has_stock_and_allowed_when_all_are_empty()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "L1", BatchSupport.Today.AddDays(30));

        var refused = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, false));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Move or write off the stock in its batches first.", await refused.Content.ReadAsStringAsync());

        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        var empty = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new MedicalDepot.Application.Inventory.StockMovementRequest(-5, StockReason.Damaged, null, BatchId: batch.Id));
        Assert.Equal(HttpStatusCode.Created, empty.StatusCode);

        var allowed = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", AsRequest(product, false));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.False((await allowed.ReadAsAsync<AdminProductDto>()).TracksExpiry);
    }
}
```

(`BatchDto`, `BatchRequest`, `BatchStatus`, `StockMovementRequest.BatchId/LotNumber/ExpiryDate` come from Task 3; this test file compiles only after Task 3's DTOs exist, so in this task add the DTO and request types first as described in Step 3 below. The `Turning_tracking_off...` test needs the Task 3 endpoints to pass; mark it `[Fact(Skip = "enabled in Task 3")]` now and remove the Skip in Task 3 Step 6.)

- [ ] **Step 2: Run to verify failure**

Run: `cd backend && dotnet test tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~TracksExpiryTests"`
Expected: build FAIL (`ProductRequest.TracksExpiry`, `BatchDto` missing).

- [ ] **Step 3: Implement**

Add the Task 3 DTO and request shapes now so the project compiles (their use cases come in Task 3). Create `backend/src/MedicalDepot.Application/Inventory/BatchDto.cs`:

```csharp
namespace MedicalDepot.Application.Inventory;

public enum BatchStatus { Ok, ExpiringSoon, Expired }

public record BatchDto(Guid Id, string LotNumber, DateOnly? ExpiryDate, int Quantity, BatchStatus Status);

/// <summary>The editable parts of a batch.</summary>
public record BatchRequest(string? LotNumber, DateOnly? ExpiryDate);
```

In `RecordStockMovement.cs` extend the request (the use case itself changes in Task 3):

```csharp
public record StockMovementRequest(
    int QuantityChange, StockReason Reason, string? Note, Guid? BatchId = null, string? LotNumber = null, DateOnly? ExpiryDate = null);
```

`ProductRules.cs`: add `bool TracksExpiry = false` as the last parameter of `ProductRequest`; in `Apply` add `product.TracksExpiry = request.TracksExpiry;`.

`AdminProductDto.cs`: add `bool TracksExpiry` as the last parameter (after `UpdatedAt`) and `p.TracksExpiry` as the last argument of the projection.

`StockLedger.cs`: add an optional `Guid? batchId = null` parameter to `Entry`, set `BatchId = batchId` in the initializer, and add:

```csharp
    /// <summary>The product's opening batch (lot OPENING, no expiry date): found, or added to the context when missing.</summary>
    public static async Task<StockBatch> GetOrCreateOpeningAsync(IAppDbContext db, Guid productId, DateTimeOffset at)
    {
        var key = StockBatch.KeyOf(StockBatch.OpeningLot);
        var existing = await db.StockBatches.FirstOrDefaultAsync(b => b.ProductId == productId && b.LotKey == key);
        if (existing is not null) return existing;
        var batch = new StockBatch { ProductId = productId, LotNumber = StockBatch.OpeningLot, LotKey = key, CreatedAt = at };
        db.StockBatches.Add(batch);
        return batch;
    }
```

`UpdateProduct.cs`: change the signature to `ExecuteAsync(Guid id, ProductRequest request, CurrentUser user)` and rewrite the body after validation:

```csharp
        // Switching expiry tracking moves stock between "no batch" and the opening batch, so it runs under the product lock,
        // against the state read after the lock (another request may have switched it first).
        await using var transaction = await db.BeginTransactionAsync();
        if (request.TracksExpiry != product.TracksExpiry)
        {
            await db.LockProductAsync(id);
            await db.Entry(product).ReloadAsync();
        }

        var before = Fields.Of(product);
        var categoryNames = await db.Categories.AsNoTracking()
            .Where(c => c.Id == product.CategoryId || c.Id == request.CategoryId)
            .ToDictionaryAsync(c => c.Id, c => c.Name);

        var now = clock.GetUtcNow();
        var openingUnits = 0;
        if (request.TracksExpiry && !product.TracksExpiry)
        {
            // Stock that has no batch yet goes into the opening batch by two equal and opposite Adjustments, so the ledger
            // stays append-only and stock on hand does not change.
            var unbatched = await db.StockMovements.Where(m => m.ProductId == id && m.BatchId == null).SumAsync(m => (int?)m.QuantityChange) ?? 0;
            if (unbatched > 0)
            {
                var opening = await StockLedger.GetOrCreateOpeningAsync(db, id, now);
                var by = user.Name ?? user.Username ?? "unknown";
                const string note = "Moved into batch OPENING when expiry tracking was turned on";
                db.StockMovements.Add(StockLedger.Entry(id, -unbatched, StockReason.Adjustment, note, by, now));
                db.StockMovements.Add(StockLedger.Entry(id, unbatched, StockReason.Adjustment, note, by, now, opening.Id));
                openingUnits = unbatched;
            }
        }
        else if (!request.TracksExpiry && product.TracksExpiry)
        {
            var inBatches = await db.StockMovements.Where(m => m.ProductId == id && m.BatchId != null).SumAsync(m => (int?)m.QuantityChange) ?? 0;
            if (inBatches > 0) return Result<AdminProductDto>.Conflict("Move or write off the stock in its batches first.");
        }

        ProductRules.Apply(product, request);
        var changes = Diff(before, Fields.Of(product), categoryNames);
        if (openingUnits > 0) changes.Add("Opening batch", null, $"{openingUnits} units");
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Products, "product.updated", $"Edited product {product.Name}", "Product", product.Id.ToString(), product.Name, changes.ToList()));
        product.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("sku", "SKU already exists.");
        }
        await transaction.CommitAsync();

        return (await AdminProjection.LoadAsync(db, id))!;
```

Add `bool TracksExpiry` to the private `Fields` record (last parameter, `p.TracksExpiry` in `Of`) and `.Add("Tracks expiry", before.TracksExpiry, after.TracksExpiry)` to `Diff`. Add `using MedicalDepot.Domain.Inventory;` and `using MedicalDepot.Application.Inventory;` as needed.

`AdminCatalogEndpoints.cs`: change the handler to pass the user:

```csharp
    private static async Task<IResult> UpdateProduct(Guid id, ProductRequest request, ClaimsPrincipal user, UpdateProduct updateProduct) =>
        (await updateProduct.ExecuteAsync(id, request, user.ToCurrentUser())).ToOk();
```
(add `using System.Security.Claims;` as `StockEndpoints.cs` does).

- [ ] **Step 4: Run tests**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~TracksExpiryTests|FullyQualifiedName~AdminCatalogTests|FullyQualifiedName~AuditCatalogSettingsTests"`
Expected: PASS (the skipped test is skipped).

- [ ] **Step 5: Commit**

```bash
git add backend && git commit -m "feat(products): tracks-expiry flag with an opening batch" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Batches in the stock ledger: receiving, batch movements, list and edit

**Files:**
- Create: `backend/src/MedicalDepot.Application/Inventory/ExpiryRules.cs`, `ListBatches.cs`, `UpdateBatch.cs`
- Modify: `backend/src/MedicalDepot.Application/Inventory/RecordStockMovement.cs`, `ListStockMovements.cs`, `StockLedger.cs`, `backend/src/MedicalDepot.Application/DependencyInjection.cs`, `backend/src/MedicalDepot.Api/Endpoints/StockEndpoints.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/RbacTests.cs` (route list), `AuditWriteRouteGuardTests.cs` (route list), `TracksExpiryTests.cs` (remove the Skip)
- Create: `backend/tests/MedicalDepot.Api.Tests/BatchTests.cs`

**Interfaces:**
- Consumes: Task 1 and 2 types; `BatchDto`, `BatchRequest`, `BatchStatus`, `StockMovementRequest` (Task 2).
- Produces: `StockMovementDto(..., Guid? BatchId = null, string? LotNumber = null)`; `ExpiryRules.StatusOf(DateOnly? expiry, DateOnly today, int alertDays) : BatchStatus`; `ExpiryRules.Today(TimeProvider)`; `ListBatches.ExecuteAsync(Guid productId) : Result<List<BatchDto>>`; `UpdateBatch.ExecuteAsync(Guid productId, Guid batchId, BatchRequest, CurrentUser) : Result<BatchDto>`; routes `GET /api/admin/products/{productId:guid}/batches` and `PUT /api/admin/products/{productId:guid}/batches/{batchId:guid}`.

- [ ] **Step 1: Write the failing tests**

`BatchTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class BatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    private static async Task<string> BodyAsync(HttpResponseMessage r) => await r.Content.ReadAsStringAsync();

    [Fact]
    public async Task Receiving_creates_a_batch_and_a_matching_lot_with_the_same_expiry_tops_it_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        Assert.Equal(HttpStatusCode.Created, (await BatchSupport.ReceiveAsync(staff, product.Id, 10, "A1", Today.AddDays(60))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await BatchSupport.ReceiveAsync(staff, product.Id, 5, " a1 ", Today.AddDays(60))).StatusCode);

        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        Assert.Equal("A1", batch.LotNumber);
        Assert.Equal(15, batch.Quantity);
        Assert.Equal(Today.AddDays(60), batch.ExpiryDate);
    }

    [Fact]
    public async Task The_same_lot_with_a_different_expiry_date_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "A1", Today.AddDays(60));

        var response = await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(90));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Contains("expiryDate", body);
        Assert.Contains($"Lot A1 already expires on {Today.AddDays(60):yyyy-MM-dd}.", body);
    }

    [Theory]
    [InlineData(null, 30, "lotNumber")]
    [InlineData("  ", 30, "lotNumber")]
    [InlineData("L", -1, "expiryDate")]
    [InlineData("L", 7400, "expiryDate")]
    public async Task Receiving_validates_the_lot_and_the_expiry_date(string? lot, int days, string field)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        var response = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new StockMovementRequest(5, StockReason.Received, null, LotNumber: lot, ExpiryDate: Today.AddDays(days)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await BodyAsync(response));
    }

    [Fact]
    public async Task Receiving_a_tracked_product_without_a_lot_or_expiry_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        var response = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(5, StockReason.Received, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Contains("lotNumber", body);
        Assert.Contains("expiryDate", body);
    }

    [Fact]
    public async Task Other_movements_of_a_tracked_product_need_a_batch_of_that_product_and_cannot_overdraw_it()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        var other = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(60));
        await BatchSupport.ReceiveAsync(staff, other.Id, 5, "Z9", Today.AddDays(60));
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        var foreign = Assert.Single(await BatchSupport.BatchesAsync(staff, other.Id));

        var none = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-1, StockReason.Damaged, null));
        var wrong = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-1, StockReason.Damaged, null, BatchId: foreign.Id));
        var over = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-6, StockReason.Damaged, null, BatchId: batch.Id));
        var ok = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-2, StockReason.Damaged, null, BatchId: batch.Id));

        Assert.Contains("Choose a batch.", await BodyAsync(none));
        Assert.Contains("Batch not found for this product.", await BodyAsync(wrong));
        Assert.Contains("Not enough stock in this batch. In batch: 5.", await BodyAsync(over));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(3, Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id)).Quantity);
    }

    [Fact]
    public async Task A_product_that_does_not_track_expiry_refuses_a_batch_or_lot()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);

        var response = await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(30));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("This product does not track expiry.", await BodyAsync(response));
    }

    [Fact]
    public async Task The_movement_history_names_the_lot()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(30));

        var history = await (await staff.GetAsync(BatchSupport.StockUrl(product.Id))).ReadAsAsync<List<StockMovementDto>>();

        Assert.Equal("A1", Assert.Single(history).LotNumber);
    }

    [Fact]
    public async Task Batches_are_listed_soonest_expiry_first_with_no_expiry_last_and_a_status()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "LATE", Today.AddDays(400));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "SOON", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "OLD", Today.AddDays(5));
        var old = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-1));

        var batches = await BatchSupport.BatchesAsync(staff, product.Id);

        Assert.Equal(["OLD", "SOON", "LATE"], batches.Select(b => b.LotNumber));
        Assert.Equal([BatchStatus.Expired, BatchStatus.ExpiringSoon, BatchStatus.Ok], batches.Select(b => b.Status));
    }

    [Fact]
    public async Task A_batch_can_be_edited_and_its_lot_stays_unique_per_product()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "A1", Today.AddDays(30));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "B2", Today.AddDays(40));
        var a1 = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "A1");
        var url = $"{BatchSupport.BatchesUrl(product.Id)}/{a1.Id}";

        var clash = await staff.PutJsonAsync(url, new BatchRequest("b2", Today.AddDays(30)));
        var noDate = await staff.PutJsonAsync(url, new BatchRequest("A1", null));
        var ok = await staff.PutJsonAsync(url, new BatchRequest("A1-NEW", Today.AddDays(31)));
        var missing = await staff.PutJsonAsync($"{BatchSupport.BatchesUrl(product.Id)}/{Guid.NewGuid()}", new BatchRequest("X", Today));

        Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);
        Assert.Contains("Lot b2 already exists for this product.", await BodyAsync(clash));
        Assert.Contains("expiryDate", await BodyAsync(noDate));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("A1-NEW", (await ok.ReadAsAsync<BatchDto>()).LotNumber);
        Assert.Equal(Today.AddDays(31), (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "A1-NEW").ExpiryDate);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Listing_batches_of_an_unknown_product_is_a_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(BatchSupport.BatchesUrl(Guid.NewGuid()))).StatusCode);
    }
}
```

Also add the two new routes: in `RbacTests.cs` `ExpectedAdminRoutes` add

```
        "GET /api/admin/products/{productId:guid}/batches => products",
        "PUT /api/admin/products/{productId:guid}/batches/{batchId:guid} => products",
```
and in `AuditWriteRouteGuardTests.cs` `ExpectedWriteRoutes` add `"PUT /api/admin/products/{productId:guid}/batches/{batchId:guid}",` under the audited list. In `TracksExpiryTests.cs` remove the `Skip`.

- [ ] **Step 2: Run to verify failure**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` (expect PASS to compile) then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~BatchTests"`
Expected: FAIL (404s, no batch handling).

- [ ] **Step 3: `ExpiryRules` (shared by Tasks 3 to 5)**

`ExpiryRules.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Reports;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>A batch with stock that is expired or expires within the alert window.</summary>
public record FlaggedBatch(Guid BatchId, Guid ProductId, string ProductName, string Sku, string LotNumber, DateOnly ExpiryDate, int Quantity);

/// <summary>What "expired" and "expiring soon" mean, in one place (D15): the dashboard, the Products filter, the bell and the batch list all use it.</summary>
internal static class ExpiryRules
{
    public const int MaxYearsAhead = 20;

    /// <summary>Today's Philippine calendar date.</summary>
    public static DateOnly Today(TimeProvider clock) => PhilippineTime.DateOf(clock.GetUtcNow());

    /// <summary>Expired is the day after the expiry date; a batch with no expiry date is never flagged.</summary>
    public static BatchStatus StatusOf(DateOnly? expiry, DateOnly today, int alertDays) =>
        expiry is not { } date ? BatchStatus.Ok
        : date < today ? BatchStatus.Expired
        : date <= today.AddDays(alertDays) ? BatchStatus.ExpiringSoon
        : BatchStatus.Ok;

    /// <summary>Every batch with stock whose expiry date is on or before today plus <paramref name="alertDays"/>, soonest first.</summary>
    public static async Task<List<FlaggedBatch>> FlaggedAsync(IAppDbContext db, DateOnly today, int alertDays)
    {
        var horizon = today.AddDays(alertDays);
        var rows = await (
            from b in db.StockBatches.AsNoTracking()
            join p in db.Products.AsNoTracking() on b.ProductId equals p.Id
            where b.ExpiryDate != null && b.ExpiryDate <= horizon
            let quantity = db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0
            where quantity > 0
            select new FlaggedBatch(b.Id, p.Id, p.Name, p.Sku, b.LotNumber, b.ExpiryDate!.Value, quantity))
            .ToListAsync();
        return rows.OrderBy(r => r.ExpiryDate).ThenBy(r => r.ProductName, StringComparer.Ordinal).ThenBy(r => r.LotNumber, StringComparer.Ordinal).ToList();
    }
}
```

- [ ] **Step 4: `ListBatches` and `UpdateBatch`**

`ListBatches.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>A product's batches, soonest expiry first (no expiry date last), empty ones included.</summary>
public sealed class ListBatches(IAppDbContext db, ISystemSettings settings, TimeProvider clock)
{
    public async Task<Result<List<BatchDto>>> ExecuteAsync(Guid productId)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Result<List<BatchDto>>.NotFound();

        var today = ExpiryRules.Today(clock);
        var days = settings.GetInt(SettingNames.ExpiryAlertDays);
        var rows = await db.StockBatches.AsNoTracking()
            .Where(b => b.ProductId == productId)
            .Select(b => new
            {
                b.Id, b.LotNumber, b.ExpiryDate,
                Quantity = db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        return rows
            .OrderBy(r => r.ExpiryDate is null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.LotNumber, StringComparer.Ordinal)
            .Select(r => new BatchDto(r.Id, r.LotNumber, r.ExpiryDate, r.Quantity, ExpiryRules.StatusOf(r.ExpiryDate, today, days)))
            .ToList();
    }
}
```

`UpdateBatch.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>Edits a batch's lot number and expiry date (a past date is allowed: stock may already have expired).</summary>
public sealed class UpdateBatch(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IAuditLog audit)
{
    public async Task<Result<BatchDto>> ExecuteAsync(Guid productId, Guid batchId, BatchRequest request, CurrentUser user)
    {
        var productName = await db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync();
        var batch = productName is null ? null : await db.StockBatches.FirstOrDefaultAsync(b => b.Id == batchId && b.ProductId == productId);
        if (batch is null) return Result<BatchDto>.NotFound();

        var errors = new ValidationErrors();
        var lot = request.LotNumber?.Trim() ?? "";
        var key = StockBatch.KeyOf(lot);
        if (lot.Length == 0) errors.Add("lotNumber", "Lot number is required.");
        else if (lot.Length > 50) errors.Add("lotNumber", "Lot number must be 50 characters or fewer.");
        else if (await db.StockBatches.AnyAsync(b => b.ProductId == productId && b.LotKey == key && b.Id != batchId))
            errors.Add("lotNumber", $"Lot {lot} already exists for this product.");
        if (request.ExpiryDate is not { } expiry) errors.Add("expiryDate", "Expiry date is required.");
        else if (expiry > ExpiryRules.Today(clock).AddYears(ExpiryRules.MaxYearsAhead))
            errors.Add("expiryDate", $"Expiry date must be within {ExpiryRules.MaxYearsAhead} years.");
        if (errors.Any) return errors;

        var changes = new ChangeSet()
            .Add("Lot number", batch.LotNumber, lot)
            .Add("Expiry date", batch.ExpiryDate?.ToString("yyyy-MM-dd"), request.ExpiryDate!.Value.ToString("yyyy-MM-dd"));
        batch.LotNumber = lot;
        batch.LotKey = key;
        batch.ExpiryDate = request.ExpiryDate;
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Stock, "batch.updated", $"Edited batch {lot} of {productName}", "Product", productId.ToString(), productName, changes.ToList()), user);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return errors.Add("lotNumber", $"Lot {lot} already exists for this product."); // lost a race with another edit
        }

        var quantity = await StockLedger.BatchOnHandAsync(db, batch.Id);
        var status = ExpiryRules.StatusOf(batch.ExpiryDate, ExpiryRules.Today(clock), settings.GetInt(SettingNames.ExpiryAlertDays));
        return new BatchDto(batch.Id, batch.LotNumber, batch.ExpiryDate, quantity, status);
    }
}
```

Add to `StockLedger`:

```csharp
    /// <summary>A batch's balance: the sum of the movements that point at it. Call after locking the product row inside a transaction.</summary>
    public static async Task<int> BatchOnHandAsync(IAppDbContext db, Guid batchId) =>
        await db.StockMovements.Where(m => m.BatchId == batchId).SumAsync(m => (int?)m.QuantityChange) ?? 0;
```

Register `services.AddScoped<ListBatches>();` and `services.AddScoped<UpdateBatch>();` in `DependencyInjection.cs` next to the stock use cases. The `BatchRequest` and `BatchDto` types already exist (Task 2).

- [ ] **Step 5: `RecordStockMovement` and `ListStockMovements`**

`ListStockMovements.cs`: extend the DTO with `Guid? BatchId = null, string? LotNumber = null` and project `m.BatchId, m.Batch!.LotNumber` (`m.Batch` is null for unbatched rows; use `m.Batch == null ? null : m.Batch.LotNumber`).

`RecordStockMovement.cs`: take `TimeProvider clock` (already there) and add the batch logic. Replace the body between product lookup and `SaveChanges` with:

```csharp
        var product = await db.Products.Where(p => p.Id == productId).Select(p => new { p.Name, p.TracksExpiry }).FirstOrDefaultAsync();
        if (product is null) return Result<StockMovementDto>.NotFound();
        var productName = product.Name;

        var now = clock.GetUtcNow();
        var today = ExpiryRules.Today(clock);
        var errors = Validate(request, product.TracksExpiry, today);
        if (errors.Any) return errors;

        await using var transaction = await db.BeginTransactionAsync();
        await db.LockProductAsync(productId);
        // Tracking may have been switched between the read above and the lock.
        if (await db.Products.Where(p => p.Id == productId).Select(p => p.TracksExpiry).FirstAsync() != product.TracksExpiry)
            return Result<StockMovementDto>.Conflict("This product's expiry tracking just changed. Try again.");

        StockBatch? batch = null;
        if (product.TracksExpiry)
        {
            if (request.Reason == StockReason.Received)
            {
                var lot = request.LotNumber!.Trim();
                var key = StockBatch.KeyOf(lot);
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.ProductId == productId && b.LotKey == key);
                if (batch is null)
                {
                    batch = new StockBatch { ProductId = productId, LotNumber = lot, LotKey = key, ExpiryDate = request.ExpiryDate, CreatedAt = now };
                    db.StockBatches.Add(batch);
                }
                else if (batch.ExpiryDate != request.ExpiryDate)
                {
                    return errors.Add("expiryDate", batch.ExpiryDate is { } existing
                        ? $"Lot {batch.LotNumber} already expires on {existing:yyyy-MM-dd}."
                        : $"Lot {batch.LotNumber} has no expiry date yet. Edit the batch to give it one.");
                }
            }
            else
            {
                batch = await db.StockBatches.FirstOrDefaultAsync(b => b.Id == request.BatchId && b.ProductId == productId);
                if (batch is null) return errors.Add("batchId", "Batch not found for this product.");
                var inBatch = await StockLedger.BatchOnHandAsync(db, batch.Id);
                if (inBatch + request.QuantityChange < 0)
                    return errors.Add("quantityChange", $"Not enough stock in this batch. In batch: {inBatch}.");
            }
        }

        var onHand = await StockLedger.OnHandAsync(db, productId);
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}.");

        var movement = StockLedger.Entry(
            productId, request.QuantityChange, request.Reason, request.Note, user.Name ?? user.Username ?? "unknown", now, batch?.Id);
        db.StockMovements.Add(movement);
        var lotText = batch is null ? "" : $" (lot {batch.LotNumber})";
        audit.Record(new AuditRecord(
            AuditAreas.Stock, "stock.moved",
            $"{request.Reason}: {(request.QuantityChange > 0 ? "+" : "")}{request.QuantityChange} × {productName}{lotText}",
            "Product", productId.ToString(), productName,
            new ChangeSet().Add("Stock on hand", onHand, onHand + request.QuantityChange).ToList()), user);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt, batch?.Id, batch?.LotNumber);
```

(`errors` is the `ValidationErrors` returned by `Validate`; reuse it for `errors.Add`.) Change `Validate(request)` to `Validate(request, tracks, today)` and append:

```csharp
        if (!tracks)
        {
            if (request.BatchId is not null || !string.IsNullOrWhiteSpace(request.LotNumber) || request.ExpiryDate is not null)
                errors.Add("batchId", "This product does not track expiry.");
        }
        else if (request.Reason == StockReason.Received)
        {
            var lot = request.LotNumber?.Trim() ?? "";
            if (lot.Length == 0) errors.Add("lotNumber", "Lot number is required.");
            else if (lot.Length > 50) errors.Add("lotNumber", "Lot number must be 50 characters or fewer.");
            if (request.ExpiryDate is not { } expiry) errors.Add("expiryDate", "Expiry date is required.");
            else if (expiry < today) errors.Add("expiryDate", "Expiry date must be today or later.");
            else if (expiry > today.AddYears(ExpiryRules.MaxYearsAhead)) errors.Add("expiryDate", $"Expiry date must be within {ExpiryRules.MaxYearsAhead} years.");
        }
        else if (request.BatchId is null)
        {
            errors.Add("batchId", "Choose a batch.");
        }
```

- [ ] **Step 6: Endpoints**

`StockEndpoints.cs`: add inside `MapStock` and below the existing handlers:

```csharp
        var batches = app.MapGroup("/api/admin/products/{productId:guid}/batches").RequirePermission(Permissions.Products);
        batches.MapGet("/", ListBatchesHandler);
        batches.MapPut("/{batchId:guid}", UpdateBatchHandler);
```
```csharp
    private static async Task<IResult> ListBatchesHandler(Guid productId, ListBatches listBatches) =>
        (await listBatches.ExecuteAsync(productId)).ToOk();

    private static async Task<IResult> UpdateBatchHandler(
        Guid productId, Guid batchId, BatchRequest request, ClaimsPrincipal user, UpdateBatch updateBatch) =>
        (await updateBatch.ExecuteAsync(productId, batchId, request, user.ToCurrentUser())).ToOk();
```

- [ ] **Step 7: Run tests and commit**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~BatchTests|FullyQualifiedName~TracksExpiryTests|FullyQualifiedName~StockTests|FullyQualifiedName~RbacMatrixTests|FullyQualifiedName~AuditWriteRouteGuardTests|FullyQualifiedName~AuditSalesStockInquiryTests"` and `dotnet test tests/MedicalDepot.Architecture.Tests --no-build` (the architecture tests need `UpdateBatch` to take `IAuditLog`; it does).
Expected: PASS.

```bash
git add backend && git commit -m "feat(stock): batches in the ledger, receiving by lot, batch list and edit" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Selling the soonest-expiring stock first, and voids

**Files:**
- Create: `backend/src/MedicalDepot.Application/Inventory/BatchAllocator.cs`
- Modify: `backend/src/MedicalDepot.Application/Sales/RecordSale.cs`, `VoidSale.cs`
- Create: `backend/tests/MedicalDepot.Api.Tests/SaleBatchTests.cs`

**Interfaces:**
- Consumes: `ExpiryRules.Today`, `StockLedger.BatchOnHandAsync`, `StockLedger.GetOrCreateOpeningAsync`, `StockLedger.Entry(..., batchId)`, `SaleLineAllocation` (Tasks 1 to 3), `BatchSupport`.
- Produces: `BatchAllocator.PoolAsync(IAppDbContext, Guid productId, DateOnly today) : Task<BatchPool>`, `BatchPool.Available`, `BatchPool.Take(int) : List<BatchSlice>?`, `BatchSlice(Guid BatchId, int Quantity)`.

- [ ] **Step 1: Write the failing tests**

`SaleBatchTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class SaleBatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    [Fact]
    public async Task A_sale_takes_the_soonest_expiring_batch_first_and_spills_into_the_next()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "LATE", Today.AddDays(200));
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "SOON", Today.AddDays(20));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 6);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 6);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal(0, balances["SOON"]);
        Assert.Equal(8, balances["LATE"]);
    }

    [Fact]
    public async Task A_batch_with_no_expiry_date_is_sold_last()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 5);
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request); // creates the OPENING batch (5, no expiry)
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "DATED", Today.AddDays(300));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 3);

        await BatchSupport.SellAsync(staff, inquiryId, itemId, 3);

        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal(2, balances["DATED"]);
        Assert.Equal(5, balances["OPENING"]);
    }

    [Fact]
    public async Task An_expired_batch_is_never_sold_and_the_sale_fails_when_unexpired_stock_is_short()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "OLD", Today.AddDays(5));
        await BatchSupport.ReceiveAsync(staff, product.Id, 2, "NEW", Today.AddDays(100));
        var old = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-1));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 3);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 3);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains($"Not enough unexpired stock for {product.Name}. Available: 2.", await response.Content.ReadAsStringAsync());
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((10, 2), (balances["OLD"], balances["NEW"])); // nothing was written
    }

    [Fact]
    public async Task A_batch_is_still_sellable_on_its_expiry_date()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 3, "TODAY", Today);
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 2);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 2);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Voiding_a_sale_returns_the_units_to_the_batches_they_came_from()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "LATE", Today.AddDays(200));
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "SOON", Today.AddDays(20));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 6);
        var sale = await (await BatchSupport.SellAsync(staff, inquiryId, itemId, 6)).ReadAsAsync<SaleDto>();

        var voided = await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((4, 10), (balances["SOON"], balances["LATE"]));
    }

    [Fact]
    public async Task Voiding_an_old_sale_of_a_product_that_is_tracked_now_returns_the_units_to_the_opening_batch()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 10);
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 4);
        var sale = await (await BatchSupport.SellAsync(staff, inquiryId, itemId, 4)).ReadAsAsync<SaleDto>(); // 6 left, no batches
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request); // OPENING holds 6

        await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(10, (await BatchSupport.BalancesAsync(factory, product.Id))["OPENING"]);
    }

    [Fact]
    public async Task A_product_that_does_not_track_expiry_sells_as_before()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5));

        var response = await BatchSupport.SellAsync(staff, inquiryId, lines[0].ItemId, 2);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(3, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
    }
}
```

- [ ] **Step 2: Run to verify failure**

Run: `cd backend && dotnet test tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~SaleBatchTests"`
Expected: FAIL (sales ignore batches: movements have no batch, balances stay put).

- [ ] **Step 3: `BatchAllocator`**

```csharp
using MedicalDepot.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inventory;

/// <summary>Units taken from one batch.</summary>
public record BatchSlice(Guid BatchId, int Quantity);

/// <summary>The sellable stock of one product, soonest expiry first, which lines take from in turn.</summary>
public sealed class BatchPool(List<(Guid Id, int Left)> batches)
{
    public int Available => batches.Sum(b => b.Left);

    /// <summary>Takes <paramref name="quantity"/> from the front of the pool; null (and nothing taken) when the pool is short.</summary>
    public List<BatchSlice>? Take(int quantity)
    {
        if (quantity > Available) return null;
        var slices = new List<BatchSlice>();
        for (var i = 0; i < batches.Count && quantity > 0; i++)
        {
            var (id, left) = batches[i];
            var take = Math.Min(left, quantity);
            if (take == 0) continue;
            slices.Add(new BatchSlice(id, take));
            batches[i] = (id, left - take);
            quantity -= take;
        }
        return slices;
    }
}

internal static class BatchAllocator
{
    /// <summary>
    /// The batches that may be sold today: stock on hand, not expired (the expiry date itself is still sellable), ordered by
    /// expiry date with undated batches last, then lot number. Call after locking the product row inside a transaction.
    /// </summary>
    public static async Task<BatchPool> PoolAsync(IAppDbContext db, Guid productId, DateOnly today)
    {
        var rows = await db.StockBatches.AsNoTracking()
            .Where(b => b.ProductId == productId && (b.ExpiryDate == null || b.ExpiryDate >= today))
            .Select(b => new
            {
                b.Id, b.LotNumber, b.ExpiryDate,
                Quantity = db.StockMovements.Where(m => m.BatchId == b.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        return new BatchPool(rows
            .Where(r => r.Quantity > 0)
            .OrderBy(r => r.ExpiryDate is null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.LotNumber, StringComparer.Ordinal)
            .Select(r => (r.Id, r.Quantity))
            .ToList());
    }
}
```

- [ ] **Step 4: `RecordSale`**

After the product lock loop and `products` load, replace the per-group on-hand check with:

```csharp
        var today = ExpiryRules.Today(clock);
        var slicesByItem = new Dictionary<Guid, List<BatchSlice>>();
        foreach (var group in chosen.GroupBy(c => c.Item.ProductId))
        {
            var product = products[group.Key];
            if (product.TracksExpiry)
            {
                // Lines of one product share the pool, so two lines for the same product cannot both take the last units.
                var pool = await BatchAllocator.PoolAsync(db, group.Key, today);
                var available = pool.Available;
                foreach (var line in group)
                {
                    var slices = pool.Take(line.Quantity);
                    if (slices is null)
                        return Result<SaleDto>.Conflict($"Not enough unexpired stock for {product.Name}. Available: {available}.");
                    slicesByItem[line.Item.Id] = slices;
                }
            }
            else
            {
                var onHand = await StockLedger.OnHandAsync(db, group.Key);
                if (onHand < group.Sum(c => c.Quantity))
                    return Result<SaleDto>.Conflict($"Not enough stock for {product.Name}. On hand: {onHand}.");
            }
        }
```

and in the line-building loop, after creating `saleLine`, replace the single `db.StockMovements.Add(...)` with:

```csharp
            if (slicesByItem.TryGetValue(item.Id, out var slices))
                foreach (var slice in slices)
                {
                    saleLine.Allocations.Add(new SaleLineAllocation { BatchId = slice.BatchId, Quantity = slice.Quantity });
                    db.StockMovements.Add(StockLedger.Entry(item.ProductId, -slice.Quantity, StockReason.Sold, SaleNotes.Sold(inquiry.Id), by, now, slice.BatchId));
                }
            else
                db.StockMovements.Add(StockLedger.Entry(item.ProductId, -quantity, StockReason.Sold, SaleNotes.Sold(inquiry.Id), by, now));
```

(`saleLine` is the `SaleLine` currently built inline in `sale.Lines.Add(new SaleLine { ... })`: assign it to a local first and add that local to `sale.Lines`.) Add `using MedicalDepot.Application.Inventory;` (already present) and `using MedicalDepot.Domain.Sales;` (present).

- [ ] **Step 5: `VoidSale`**

Load allocations with the sale and decide per line:

```csharp
        var sale = await db.Sales.Include(s => s.Lines).ThenInclude(l => l.Allocations).FirstOrDefaultAsync(s => s.Id == saleId);
        ...
        var tracked = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.TracksExpiry);
        foreach (var line in sale.Lines)
        {
            var note = SaleNotes.Void(sale.InquiryId);
            if (!tracked[line.ProductId])
                db.StockMovements.Add(StockLedger.Entry(line.ProductId, line.Quantity, StockReason.Returned, note, by, now));
            else if (line.Allocations.Count > 0)
                foreach (var allocation in line.Allocations)
                    db.StockMovements.Add(StockLedger.Entry(line.ProductId, allocation.Quantity, StockReason.Returned, note, by, now, allocation.BatchId));
            else
            {
                // Sold before the product tracked expiry: the units come back to its opening batch.
                var opening = await StockLedger.GetOrCreateOpeningAsync(db, line.ProductId, now);
                db.StockMovements.Add(StockLedger.Entry(line.ProductId, line.Quantity, StockReason.Returned, note, by, now, opening.Id));
            }
        }
```
(Replace the existing one-line `foreach` that adds Returned movements.) A product not in `tracked` cannot happen (lines reference existing products).

- [ ] **Step 6: Run tests and commit**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~SaleBatchTests|FullyQualifiedName~SaleRecordTests|FullyQualifiedName~SaleVoidTests|FullyQualifiedName~SaleInquiryRulesTests|FullyQualifiedName~SalesPersistenceTests"`
Expected: PASS.

```bash
git add backend && git commit -m "feat(sales): sell the soonest-expiring batch first and void back into the same batches" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Alerts API: dashboard, Products filter and notifications

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Dashboard/GetDashboardSummary.cs`, `backend/src/MedicalDepot.Application/Catalog/ListProducts.cs`, `backend/src/MedicalDepot.Api/Endpoints/AdminCatalogEndpoints.cs`, `backend/src/MedicalDepot.Application/DependencyInjection.cs`, `backend/src/MedicalDepot.Api/Program.cs`
- Create: `backend/src/MedicalDepot.Application/Notifications/GetNotifications.cs`, `backend/src/MedicalDepot.Api/Endpoints/NotificationEndpoints.cs`
- Create: `backend/tests/MedicalDepot.Api.Tests/ExpiryAlertsTests.cs`, `backend/tests/MedicalDepot.Api.Tests/NotificationsTests.cs`

**Interfaces:**
- Consumes: `ExpiryRules.FlaggedAsync`, `ExpiryRules.Today`, `FlaggedBatch`, `IPermissionStore.Has`, `InquiryQueries.DueOn` (existing extension used by the dashboard).
- Produces: dashboard JSON fields `expiredBatches`, `expiredUnits`, `expiringSoonBatches`, `expiringSoonUnits`, `expiryList[] { productId, productName, sku, batchId, lotNumber, expiryDate, quantity, daysLeft }`; `AdminProductQuery(..., string? Expiry = null)`; `GET /api/admin/products?expiry=expired|soon`; `GET /api/notifications` returning `{ expired, expiringSoon, lowStock, followUpsDue, expiryAlertDays }` (nullable ints except the last).

- [ ] **Step 1: Write the failing tests**

`ExpiryAlertsTests.cs` (dashboard and filter; all data created through the API, expiry dates set with `BatchSupport.SetExpiryAsync`; because the class shares one database, assert on the product's own rows, and use `expiry_alert_days` default 90):

```csharp
using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class ExpiryAlertsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    /// <summary>Arranges one tracked product with an expired batch (4 units), one expiring in 90 days (3), one in 91 days (2) and one far off (1).</summary>
    private async Task<(HttpClient Owner, Application.Catalog.AdminProductDto Product)> ArrangeAsync()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 4, "EXP", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(owner, product.Id, 3, "EDGE", Today.AddDays(90));
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "PAST-EDGE", Today.AddDays(91));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "FAR", Today.AddDays(500));
        var exp = (await BatchSupport.BatchesAsync(owner, product.Id)).Single(b => b.LotNumber == "EXP");
        await BatchSupport.SetExpiryAsync(owner, product.Id, exp, Today.AddDays(-2));
        return (owner, product);
    }

    private static async Task<DashboardSummary> SummaryAsync(HttpClient client) =>
        await (await client.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

    [Fact]
    public async Task The_dashboard_counts_expired_and_expiring_soon_batches_with_their_units_and_lists_them_soonest_first()
    {
        var (owner, product) = await ArrangeAsync();

        var summary = await SummaryAsync(owner);

        var mine = summary.ExpiryList.Where(i => i.ProductId == product.Id).ToList();
        Assert.Equal(["EXP", "EDGE"], mine.Select(i => i.LotNumber)); // 91 days out and FAR are not flagged
        Assert.Equal(-2, mine[0].DaysLeft);
        Assert.Equal(90, mine[1].DaysLeft);
        Assert.True(summary.ExpiredBatches >= 1 && summary.ExpiredUnits >= 4);
        Assert.True(summary.ExpiringSoonBatches >= 1 && summary.ExpiringSoonUnits >= 3);
    }

    [Fact]
    public async Task An_empty_batch_is_not_flagged()
    {
        var (owner, product) = await ArrangeAsync();
        var exp = (await BatchSupport.BatchesAsync(owner, product.Id)).Single(b => b.LotNumber == "EXP");
        await owner.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new Application.Inventory.StockMovementRequest(-4, Domain.Inventory.StockReason.Expired, null, BatchId: exp.Id));

        var summary = await SummaryAsync(owner);

        Assert.DoesNotContain(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "EXP");
    }

    [Fact]
    public async Task The_products_list_filters_by_expired_and_by_expiring_soon()
    {
        var (owner, product) = await ArrangeAsync();

        var expired = await (await owner.GetAsync("/api/admin/products?expiry=expired&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();
        var soon = await (await owner.GetAsync("/api/admin/products?expiry=soon&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();
        var ignored = await (await owner.GetAsync("/api/admin/products?expiry=nonsense&pageSize=100")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Contains(expired.Items, p => p.Id == product.Id);
        Assert.Contains(soon.Items, p => p.Id == product.Id);
        Assert.True(ignored.Total >= expired.Total);
    }

    [Fact]
    public async Task The_alert_window_comes_from_the_expiry_alert_days_setting()
    {
        var (owner, product) = await ArrangeAsync();
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var _ = await SettingsApi.OverrideAsync(superAdmin, "expiry_alert_days", "100");

        var summary = await SummaryAsync(owner);

        Assert.Contains(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "PAST-EDGE"); // 91 days now counts
        Assert.DoesNotContain(summary.ExpiryList, i => i.ProductId == product.Id && i.LotNumber == "FAR");
    }

    [Fact]
    public async Task The_list_is_capped_by_the_dashboard_expiry_list_size_setting()
    {
        var (owner, _) = await ArrangeAsync();
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var _ = await SettingsApi.OverrideAsync(superAdmin, "dashboard_expiry_list_size", "1");

        Assert.Single((await SummaryAsync(owner)).ExpiryList);
    }
}
```

(The class shares one database, so other tests' flagged batches may also be in the summary; every assertion above is about this test's own product or about the list cap.)

`NotificationsTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class NotificationsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<NotificationsDto> GetAsync(HttpClient client) =>
        await (await client.GetAsync("/api/notifications")).ReadAsAsync<NotificationsDto>();

    [Fact]
    public async Task Anonymous_callers_get_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/notifications")).StatusCode);
    }

    [Fact]
    public async Task Staff_see_stock_and_follow_up_groups_but_an_investor_sees_none()
    {
        var staff = await GetAsync(await factory.ClientAsync(Roles.Staff));
        var investor = await GetAsync(await factory.ClientAsync(Roles.Investor));

        Assert.NotNull(staff.Expired);
        Assert.NotNull(staff.ExpiringSoon);
        Assert.NotNull(staff.LowStock);
        Assert.NotNull(staff.FollowUpsDue);
        Assert.Equal(90, staff.ExpiryAlertDays);
        Assert.Null(investor.Expired);
        Assert.Null(investor.ExpiringSoon);
        Assert.Null(investor.LowStock);
        Assert.Null(investor.FollowUpsDue);
    }

    [Fact]
    public async Task The_counts_follow_the_data()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var before = await GetAsync(owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "SOON", BatchSupport.Today.AddDays(5));

        var after = await GetAsync(owner);

        Assert.Equal(before.ExpiringSoon + 1, after.ExpiringSoon);
        Assert.Equal(before.Expired, after.Expired);
    }
}
```

- [ ] **Step 2: Run to verify failure**

Run: `cd backend && dotnet test tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~ExpiryAlertsTests|FullyQualifiedName~NotificationsTests"`
Expected: build FAIL (`DashboardSummary.ExpiryList`, `NotificationsDto` missing).

- [ ] **Step 3: Dashboard**

`GetDashboardSummary.cs`: add records and fields.

```csharp
public record ExpiryListItem(
    Guid ProductId, string ProductName, string Sku, Guid BatchId, string LotNumber, DateOnly ExpiryDate, int Quantity, int DaysLeft);
```
Append to `DashboardSummary`: `int ExpiredBatches, int ExpiredUnits, int ExpiringSoonBatches, int ExpiringSoonUnits, IReadOnlyList<ExpiryListItem> ExpiryList` (after `LowStock`). In `ExecuteAsync` before `return`:

```csharp
        var today = ExpiryRules.Today(clock);
        var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
        var expired = flagged.Where(f => f.ExpiryDate < today).ToList();
        var soon = flagged.Where(f => f.ExpiryDate >= today).ToList();
```
and pass `ExpiredBatches: expired.Count, ExpiredUnits: expired.Sum(f => f.Quantity), ExpiringSoonBatches: soon.Count, ExpiringSoonUnits: soon.Sum(f => f.Quantity), ExpiryList: flagged.Take(settings.GetInt(SettingNames.DashboardExpiryListSize)).Select(f => new ExpiryListItem(f.ProductId, f.ProductName, f.Sku, f.BatchId, f.LotNumber, f.ExpiryDate, f.Quantity, f.ExpiryDate.DayNumber - today.DayNumber)).ToList()` (the existing `today` variable for follow-ups can be reused: `PhilippineTime.DateOf(clock.GetUtcNow())` is the same value). Add `using MedicalDepot.Application.Inventory;`.

- [ ] **Step 4: Products filter**

`ListProducts.cs`: `public record AdminProductQuery(string? Search, Guid? CategoryId, bool LowStockOnly, int Page, int? PageSize, string? Expiry = null);` and in `ExecuteAsync` after the low-stock filter:

```csharp
        if (request.Expiry is "expired" or "soon")
        {
            var today = ExpiryRules.Today(clock);
            var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
            var ids = flagged
                .Where(f => request.Expiry == "expired" ? f.ExpiryDate < today : f.ExpiryDate >= today)
                .Select(f => f.ProductId).Distinct().ToList();
            query = query.Where(p => ids.Contains(p.Id));
        }
```
(`ListProducts` needs `TimeProvider clock` in its constructor.) `AdminCatalogEndpoints.cs`: add a `string? expiry = null` parameter to the list handler and pass it as the last argument of `AdminProductQuery`.

- [ ] **Step 5: Notifications**

`GetNotifications.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Notifications;

/// <summary>A group is null when the caller's permissions do not cover it (the bell hides it); 0 hides its row.</summary>
public record NotificationsDto(int? Expired, int? ExpiringSoon, int? LowStock, int? FollowUpsDue, int ExpiryAlertDays);

/// <summary>The "needs attention" counts for the admin bell, derived live and limited to what the caller may open.</summary>
public sealed class GetNotifications(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public async Task<Result<NotificationsDto>> ExecuteAsync(IReadOnlyList<string> roles)
    {
        var days = settings.GetInt(SettingNames.ExpiryAlertDays);
        var today = ExpiryRules.Today(clock);
        int? expired = null, soon = null, low = null, followUps = null;

        if (permissions.Has(roles, Permissions.Products))
        {
            var flagged = await ExpiryRules.FlaggedAsync(db, today, days);
            expired = flagged.Count(f => f.ExpiryDate < today);
            soon = flagged.Count(f => f.ExpiryDate >= today);
            low = await db.Products.AsNoTracking().CountAsync(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);
        }
        if (permissions.Has(roles, Permissions.Inquiries))
            followUps = await db.Inquiries.DueOn(today).CountAsync();

        return new NotificationsDto(expired, soon, low, followUps, days);
    }
}
```

`NotificationEndpoints.cs`:

```csharp
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Notifications;

namespace MedicalDepot.Api.Endpoints;

public static class NotificationEndpoints
{
    /// <summary>Not under /api/admin: those routes each need exactly one module permission, and this one only needs a sign-in.</summary>
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", Get).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Get(System.Security.Claims.ClaimsPrincipal user, GetNotifications getNotifications) =>
        (await getNotifications.ExecuteAsync(user.ToCurrentUser().Roles)).ToOk();
}
```

Register `services.AddScoped<GetNotifications>();` and call `app.MapNotifications();` after `app.MapAudit();` in `Program.cs`.

- [ ] **Step 6: Run tests and commit**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~ExpiryAlertsTests|FullyQualifiedName~NotificationsTests|FullyQualifiedName~DashboardTests|FullyQualifiedName~AdminCatalogTests|FullyQualifiedName~RbacMatrixTests"`
Expected: PASS. (`DashboardTests` may construct `DashboardSummary`; fix by adding the new arguments.)

```bash
git add backend && git commit -m "feat(alerts): expiry figures on the dashboard, a products filter and the notifications endpoint" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 6: Demo data

**Files:**
- Modify: `backend/src/MedicalDepot.Infrastructure/Seeding/DemoDataSeeder.cs`, `backend/tests/MedicalDepot.Api.Tests/DemoDataSeederTests.cs`

**Interfaces:**
- Consumes: `StockBatch`, `Product.TracksExpiry`, `StockMovement.BatchId`.

- [ ] **Step 1: Failing test** — add to `DemoDataSeederTests.cs` a test (follow the file's existing way of seeding a fresh database) asserting that after seeding: some products track expiry; for each tracked product the sum of its batch balances equals its stock on hand; at least one batch has an expiry date before today, at least one within 90 days, and at least one after 90 days.

```csharp
    [Fact]
    public async Task Tracked_demo_products_have_batches_that_add_up_and_cover_expired_soon_and_fine()
    {
        // Seed a scratch database exactly as the neighbouring tests in this class do, giving `db`, then:
        var tracked = await db.Products.Where(p => p.TracksExpiry).ToListAsync();
        Assert.NotEmpty(tracked);
        foreach (var p in tracked)
            Assert.Equal(
                await db.StockMovements.Where(m => m.ProductId == p.Id).SumAsync(m => (int?)m.QuantityChange) ?? 0,
                await db.StockMovements.Where(m => m.ProductId == p.Id && m.BatchId != null).SumAsync(m => (int?)m.QuantityChange) ?? 0);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var dates = await db.StockBatches.Select(b => b.ExpiryDate).ToListAsync();
        Assert.Contains(dates, d => d < today);
        Assert.Contains(dates, d => d >= today && d <= today.AddDays(90));
        Assert.Contains(dates, d => d > today.AddDays(90));
    }
```
(Write it out with the seeding call and context the neighbouring tests use; the commented lines are the assertions to keep.)

- [ ] **Step 2: Implement** — in `DemoDataSeeder.SeedAsync`, replace the single `db.StockMovements.AddRange(...)` for tracked SKUs. Add before it:

```csharp
        // Pharmacy products that expire get batches: one already expired, one expiring soon, the rest comfortably ahead.
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).DateTime);
        var batchPlan = new Dictionary<string, (string Lot, int Days, int Quantity)[]>
        {
            ["PCM500"] = [("PCM-2301", -20, 40), ("PCM-2402", 45, 160), ("PCM-2503", 300, 200)],
            ["IBU200"] = [("IBU-1108", 60, 30)],
            ["AMX500"] = [("AMX-0907", 20, 20), ("AMX-1204", 400, 100)],
            ["MULTI30"] = [("MV-5521", 500, 25)],
            ["ALC500"] = [("ALC-7710", 200, 80)],
            ["VITC500"] = [],
        };
```
then replace the existing `db.StockMovements.AddRange(...)` with:

```csharp
        foreach (var (product, stock) in catalogue)
        {
            if (batchPlan.TryGetValue(product.Sku, out var lots))
            {
                if (lots.Sum(l => l.Quantity) != stock)
                    throw new InvalidOperationException($"Demo batches for {product.Sku} must add up to its stock ({stock}).");
                product.TracksExpiry = true;
                foreach (var (lot, days, quantity) in lots)
                {
                    var batch = new StockBatch
                    {
                        ProductId = product.Id, LotNumber = lot, LotKey = StockBatch.KeyOf(lot), ExpiryDate = today.AddDays(days), CreatedAt = now,
                    };
                    db.StockBatches.Add(batch);
                    db.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.Id, QuantityChange = quantity, Reason = StockReason.Received, Note = "Demo opening stock",
                        CreatedBy = "Demo data", CreatedAt = now, BatchId = batch.Id,
                    });
                }
            }
            else if (stock > 0)
            {
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = product.Id, QuantityChange = stock, Reason = StockReason.Received, Note = "Demo opening stock",
                    CreatedBy = "Demo data", CreatedAt = now,
                });
            }
        }
```
(`db.Products.AddRange(...)` stays before it; the `batchPlan` quantities above add up to the stock figures in the `Add(...)` calls: PCM500 400, IBU200 30, AMX500 120, MULTI30 25, ALC500 80, VITC500 0.) The later demo inquiries and sales that read stock are unaffected because totals do not change.

- [ ] **Step 3: Run and commit**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~DemoDataSeederTests"`
Expected: PASS.

```bash
git add backend && git commit -m "feat(demo): batches with expired, expiring and fine lots for the demo catalogue" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 7: Frontend foundations: types, API, test fixtures, product form switch and Products filters

**Files:**
- Modify: `frontend/src/features/products/types.ts`, `api.ts`, `ProductFormPage.tsx`, `ProductsPage.tsx`, `frontend/src/shared/test/fixtures.ts`, tests `ProductFormPage.test.tsx`, `ProductsPage.test.tsx`
- Modify: `frontend/src/features/inquiries/InquiriesPage.tsx` (follow-up link while mounted)

**Interfaces:**
- Produces: `AdminProduct.tracksExpiry`, `ProductInput.tracksExpiry`; `StockMovement.batchId/lotNumber`; `StockMovementInput.batchId?/lotNumber?/expiryDate?`; `Batch`, `BatchStatus`, `BatchInput`; `productsApi.batches(productId)`, `productsApi.updateBatch(productId, batchId, input)`; `AdminProductFilters.expiry?: 'expired' | 'soon'`.

- [ ] **Step 1: Types and API**

`types.ts`: add `tracksExpiry: boolean` to `AdminProduct` and `ProductInput`; `batchId: string | null; lotNumber: string | null` to `StockMovement`; to `StockMovementInput` add `batchId?: string | null; lotNumber?: string | null; expiryDate?: string | null`; and:

```ts
export type BatchStatus = 'Ok' | 'ExpiringSoon' | 'Expired'
export interface Batch {
  id: string
  lotNumber: string
  /** yyyy-MM-dd, or null for an opening batch nobody has dated yet. */
  expiryDate: string | null
  quantity: number
  status: BatchStatus
}
export interface BatchInput {
  lotNumber: string
  expiryDate: string
}
```

`api.ts`: add `expiry?: 'expired' | 'soon'` to `AdminProductFilters`, and

```ts
  batches: (productId: string) => api<Batch[]>(`/admin/products/${productId}/batches`),
  updateBatch: (productId: string, batchId: string, input: BatchInput) =>
    api<Batch>(`/admin/products/${productId}/batches/${batchId}`, { method: 'PUT', body: input }),
```
(import `Batch`, `BatchInput`). `fixtures.ts`: add `tracksExpiry: false` to `adminProduct()` defaults and `batchId: null, lotNumber: null` wherever a stock movement fixture is built.

- [ ] **Step 2: Failing tests**

`ProductFormPage.test.tsx`: (a) a new Pharmacy product shows the "Tracks expiry (lot numbers and expiry dates)" checkbox ticked, and choosing the Medical equipment type unticks it; (b) saving a new product sends `tracksExpiry: true` in the POST body; (c) editing an untracked product leaves it unticked and saving sends `tracksExpiry: false`; (d) a 409 from the save shows the server message ("Move or write off the stock in its batches first.") in an alert. Use the file's existing helpers (`mockApi`, `renderRoute`, `server.callsTo`) the way its neighbouring tests do.

`ProductsPage.test.tsx`: (a) opening `/admin/products?expiry=expired` calls the API with `expiry=expired` and the Expiry select shows "Expired"; (b) `/admin/products?lowStock=1` calls with `lowStockOnly=true` and ticks "Low stock only"; (c) choosing "Expiring soon" in the select requests `expiry=soon` and updates the URL; (d) following a link to `?expiry=soon` while the page is already open (navigate with the router) changes the filter.

Run: `cd frontend && npx vitest run src/features/products/ProductFormPage.test.tsx src/features/products/ProductsPage.test.tsx`. Expected: FAIL.

- [ ] **Step 3: Product form**

In `ProductFormPage.tsx` add `tracksExpiry: boolean` to `FormValues`, `emptyValues.tracksExpiry = true` (its default `productType` is `'Pharmacy'`), `tracksExpiry: p.tracksExpiry` in `fromProduct`, `tracksExpiry: v.tracksExpiry` in the request builder, and `'tracksExpiry'` is not a server field error key, so leave the error-key list alone. In the product-type `onChange`, for a **new** product only (`!product`), also set `tracksExpiry: productType === 'Pharmacy'`. Render after the prescription checkbox:

```tsx
      <CheckField
        id="tracksExpiry"
        label="Tracks expiry (lot numbers and expiry dates)"
        checked={values.tracksExpiry}
        onChange={(checked) => set('tracksExpiry', checked)}
      />
```
Read how the page's `onError` handles non-400 errors; if a 409 `ApiError` falls through to a generic message, show `error.message` in the existing form-level alert so the batch message reaches the user.

- [ ] **Step 4: Products page filters from the URL**

Replace the `lowStockOnly` state with URL state: `const [params, setParams] = useSearchParams()`, `const lowStockOnly = params.get('lowStock') === '1'`, `const expiry = params.get('expiry') === 'expired' || params.get('expiry') === 'soon' ? (params.get('expiry') as 'expired' | 'soon') : ''`. Writing helper:

```tsx
  function setFilter(key: 'lowStock' | 'expiry', value: string | null) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next, { replace: true })
    setPage(1)
  }
```
Add `expiry` to the query key and to `productsApi.products({ ..., lowStockOnly, expiry: expiry || undefined, page })`. Replace the `CheckField` handler with `setFilter('lowStock', checked ? '1' : null)` and add beside it:

```tsx
        <div className="field filters__select">
          <label htmlFor="product-expiry">Expiry</label>
          <select id="product-expiry" value={expiry} onChange={(event) => setFilter('expiry', event.target.value || null)}>
            <option value="">Any</option>
            <option value="expired">Expired</option>
            <option value="soon">Expiring soon</option>
          </select>
        </div>
```
Import `useSearchParams` from `react-router-dom`.

- [ ] **Step 5: Inquiries page link while mounted**

Read `InquiriesPage.tsx`. Where it reads `?followUp=due` once to open on the chip, make the chip follow the URL instead: derive "follow-up due selected" from `useSearchParams()` (setting or clearing `followUp` when the chip changes), so a bell link to `/admin/inquiries?followUp=due` works while the page is open. Add one test to the page's test file: navigating to `?followUp=due` while on the page selects the "Follow-up due" chip.

- [ ] **Step 6: Run and commit**

Run: `cd frontend && npx tsc -b && npx eslint src && npx vitest run src/features/products src/features/inquiries`
Expected: no type or lint errors; tests PASS.

```bash
git add frontend && git commit -m "feat(products): tracks-expiry switch and expiry filters driven by the URL" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 8: Stock panel: batches table, receiving by lot, batch select

**Files:**
- Create: `frontend/src/features/products/BatchesTable.tsx`, `frontend/src/features/products/BatchesTable.test.tsx`
- Modify: `frontend/src/features/products/StockPanel.tsx`, `StockPanel.test.tsx`, `frontend/src/shared/styles/global.css`

**Interfaces:**
- Consumes: `productsApi.batches`, `productsApi.updateBatch`, `productsApi.recordStock`, types from Task 7.
- Produces: `<BatchesTable product={AdminProduct} />` (self-fetching, edit inline, hides empty batches behind a toggle).

- [ ] **Step 1: Failing tests**

`BatchesTable.test.tsx` (mock `GET /api/admin/products/p1/batches` with three batches: expired lot with 4, expiring-soon lot with 3, empty lot with 0): (a) rows show lot, date, on hand and an "Expired" / "Expiring soon" badge; (b) the empty batch is hidden until "Show empty batches" is ticked; (c) Edit opens lot and date fields, Save sends `PUT .../batches/{id}` with `{ lotNumber, expiryDate }` and the list refreshes; (d) a 400 error for `lotNumber` shows next to the field.

`StockPanel.test.tsx` additions for a product with `tracksExpiry: true`: (a) the Batches table renders; (b) with reason Received the form shows "Lot number" and "Expiry date" fields and no batch select, and Record movement posts `{ quantityChange, reason: 'Received', lotNumber, expiryDate, note }`; (c) with reason Damaged it shows a "Batch" select listing `lot (expires date, n on hand)`, and the post includes `batchId`; (d) submitting without a lot or batch shows a field error from the server's 400; (e) for an untracked product none of this shows and the existing behaviour is unchanged; (f) the history shows the lot after the reason (`— lot A1`).

Run: `cd frontend && npx vitest run src/features/products/BatchesTable.test.tsx src/features/products/StockPanel.test.tsx`. Expected: FAIL.

- [ ] **Step 2: `BatchesTable`**

Implementation outline (complete the markup in the existing style, `card`/`stack`/`row` classes, `badge badge--bad` for Expired and `badge badge--warn` for Expiring soon; reuse the badge classes that exist in `global.css`, adding `.badge--warn` using the warning colour variables if missing):

```tsx
export function BatchesTable({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const [showEmpty, setShowEmpty] = useState(false)
  const [editing, setEditing] = useState<string | null>(null)
  const batches = useQuery({ queryKey: ['admin', 'batches', product.id], queryFn: () => productsApi.batches(product.id) })
  // ...a row per batch: lot, expiry (formatDate or "No expiry date"), quantity, status badge, Edit button.
  // Editing row: two inputs (lot text, expiry type="date") + Save / Cancel; Save calls productsApi.updateBatch and then
  // invalidates ['admin'] so the stock panel, dashboard and bell refresh.
}
```
Show only batches with `quantity > 0` unless `showEmpty`; an empty list reads "No batches with stock." The table is a real `<table>` with a caption "Batches" (headers Lot, Expires, On hand, plus an sr-only Actions header) so it reads well on phones with the existing responsive table CSS; follow the audit table's approach if a card layout is needed under 640px.

- [ ] **Step 3: `StockPanel`**

Add state `lotNumber`, `expiryDate`, `batchId`; load `batches` with the same query key as the table (it is cached) only when `product.tracksExpiry`. When `product.tracksExpiry`:
- reason `Received`: render `<Field id="stock-lot" label="Lot number" error={firstError(errors, 'lotNumber')}>` and `<Field id="stock-expiry" label="Expiry date" error={firstError(errors, 'expiryDate')}><input type="date" min={todayIso} .../></Field>`;
- other reasons: `<Field id="stock-batch" label="Batch" error={firstError(errors, 'batchId')}>` with a select whose first option is "Choose a batch" and whose options are every batch with `quantity > 0` as `` `${b.lotNumber} · ${b.expiryDate ?? 'no expiry'} · ${b.quantity} on hand` `` (an expired batch is listed too, labelled "(expired)").
Add `'lotNumber', 'expiryDate', 'batchId'` to `fieldKeys`. In `onSubmit` build the input with `lotNumber`/`expiryDate` for Received and `batchId` otherwise (only when tracked), clear those fields on success, and render `<BatchesTable product={product} />` above the form when tracked. In the history item add `{m.lotNumber ? ` — lot ${m.lotNumber}` : ''}` before the note. `todayIso` is the Philippine date: use `new Date(Date.now() + 8 * 3600_000).toISOString().slice(0, 10)`.

- [ ] **Step 4: Run and commit**

Run: `cd frontend && npx tsc -b && npx eslint src && npx vitest run src/features/products`
Expected: PASS.

```bash
git add frontend && git commit -m "feat(stock): batches table, receiving by lot and batch choice in the stock panel" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 9: Dashboard expiry cards, list and write-off

**Files:**
- Modify: `frontend/src/features/dashboard/types.ts`, `DashboardPage.tsx`, `DashboardPage.test.tsx`, `frontend/src/shared/styles/global.css`

**Interfaces:**
- Consumes: `productsApi.recordStock` (import from `@/features/products`; if the products feature's `index.ts` does not export `productsApi`, export it there), dashboard fields from Task 5.

- [ ] **Step 1: Types**

```ts
export interface ExpiryListItem {
  productId: string
  productName: string
  sku: string
  batchId: string
  lotNumber: string
  expiryDate: string
  quantity: number
  daysLeft: number
}
```
and on `DashboardSummary`: `expiredBatches: number; expiredUnits: number; expiringSoonBatches: number; expiringSoonUnits: number; expiryList: ExpiryListItem[]`. Update the summary fixture in `DashboardPage.test.tsx` (and any other test that builds a `DashboardSummary`) with zeros and an empty list.

- [ ] **Step 2: Failing tests** (`DashboardPage.test.tsx`)

(a) The page shows an **Expired** card ("2 batches", hint "9 units") and an **Expiring soon** card; (b) a heading "Expiring and expired stock" and a list (`aria-label="Expiring stock"`) with product (a link to `/admin/products/{id}` for someone with `products`), lot, date, quantity and "expired 2 days ago" / "5 days left" / "expires today"; (c) with no flagged batches the list reads "No stock is expiring soon."; (d) an expired row has a **Write off** button for someone with `products`; clicking it shows "Write off 4 units of lot L1?" with **Confirm** and **Cancel**; Confirm posts `{ quantityChange: -4, reason: 'Expired', note: 'Written off: expired lot L1', batchId }` to `/api/admin/products/{id}/stock-movements` and refreshes the dashboard; Cancel closes the question; (e) a user without `products` (Investor) sees the cards and rows but no Write off button and no product links; (f) a server error on Confirm shows its message in an alert on that row.

Run: `cd frontend && npx vitest run src/features/dashboard`. Expected: FAIL.

- [ ] **Step 3: Implement**

Add two `Stat` cards after "Out of stock" ("Expired": `${expiredBatches} ${expiredBatches === 1 ? 'batch' : 'batches'}` with hint `${expiredUnits} units`; "Expiring soon" likewise). Add a section below the low-stock list:

```tsx
      <h2>Expiring and expired stock</h2>
      {data.expiryList.length === 0 ? (
        <p>No stock is expiring soon.</p>
      ) : (
        <ul className="list-grid" aria-label="Expiring stock">
          {data.expiryList.map((item) => (
            <ExpiryRow key={item.batchId} item={item} canWriteOff={canOpenProducts} />
          ))}
        </ul>
      )}
```
`ExpiryRow` (same file or `ExpiryRow.tsx`): renders name (link when `canWriteOff`), `(sku)`, "Lot {lot} · {formatDate(expiryDate)} · {quantity} units", a badge (`Expired` red when `daysLeft < 0`, otherwise amber), and the relative text `daysLeftText(daysLeft)`: `< 0` → `expired ${-d} day(s) ago`, `0` → `expires today`, else `${d} day(s) left`. For `daysLeft < 0` and `canWriteOff`, a Write off button toggles an inline confirmation (`role="group"` with the question, **Confirm**, **Cancel**); Confirm runs a `useMutation` calling `productsApi.recordStock(item.productId, { quantityChange: -item.quantity, reason: 'Expired', note: `Written off: expired lot ${item.lotNumber}`, batchId: item.batchId })`, then `queryClient.invalidateQueries({ queryKey: ['admin'] })`; on error show `error.message` (or the first server error) in a `role="alert"`.

Add small CSS only if needed (`.expiry-row` spacing); reuse `card row row--between` like the low-stock rows.

- [ ] **Step 4: Run and commit**

Run: `cd frontend && npx tsc -b && npx eslint src && npx vitest run src/features/dashboard`
Expected: PASS.

```bash
git add frontend && git commit -m "feat(dashboard): expired and expiring-soon cards, list and write-off" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 10: The notification bell

**Files:**
- Create: `frontend/src/features/notifications/types.ts`, `api.ts`, `NotificationBell.tsx`, `NotificationBell.test.tsx`, `index.ts`
- Modify: `frontend/src/app/layouts/AdminLayout.tsx` (and its test), `frontend/src/shared/test/auth.ts`, `frontend/src/shared/styles/global.css`

**Interfaces:**
- Consumes: `GET /api/notifications` (Task 5), `useAuth().can` (existing).
- Produces: `<NotificationBell />`; `notificationsApi.get()`; `Notifications` type.

- [ ] **Step 1: Types and API**

```ts
// types.ts
export interface Notifications {
  expired: number | null
  expiringSoon: number | null
  lowStock: number | null
  followUpsDue: number | null
  expiryAlertDays: number
}
```
```ts
// api.ts
import { api } from '@/shared/api/client'
import type { Notifications } from './types'

export const notificationsApi = {
  get: () => api<Notifications>('/notifications'),
}
```
`index.ts`: `export { NotificationBell } from './NotificationBell'`.

- [ ] **Step 2: Failing tests** (`NotificationBell.test.tsx`)

Render `<NotificationBell />` inside the app's test router with `mockApi({ ...signedIn('Owner'), 'GET /api/notifications': () => ({ expired: 3, expiringSoon: 5, lowStock: 4, followUpsDue: 2, expiryAlertDays: 90 }) })` (follow `DashboardPage.test.tsx` for how a component inside the authenticated app is rendered). Cases:
1. The button is named "Notifications, 14 alerts" and shows the badge "14".
2. A total above 99 shows "99+" while the name still carries the real count.
3. A total of 0 hides the badge; the button is named "Notifications".
4. Clicking opens a region named "Notifications" with links "3 batches expired" → `/admin/products?expiry=expired`, "5 batches expiring within 90 days" → `/admin/products?expiry=soon`, "4 products low on stock" → `/admin/products?lowStock=1`, "2 follow-ups due" → `/admin/inquiries?followUp=due`; `aria-expanded` is true. Singulars: "1 batch expired", "1 product low on stock", "1 follow-up due".
5. Zero counts hide their row; all zero shows "You're all caught up."
6. A `null` group is not shown at all, and when all four are `null` the bell is not rendered.
7. Escape closes the panel and focus returns to the bell; clicking outside closes it; following a link closes it.
8. The query refetches on a 60-second interval (use `vi.useFakeTimers()` and advance 60 s; expect a second call) .

Run: `cd frontend && npx vitest run src/features/notifications`. Expected: FAIL.

- [ ] **Step 3: Component**

```tsx
import { useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { notificationsApi } from './api'

const BellIcon = () => (
  <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false">
    <path d="M6 9a6 6 0 0 1 12 0c0 5 2 6 2 6H4s2-1 2-6M10 19a2 2 0 0 0 4 0" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" fill="none" />
  </svg>
)

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

export function NotificationBell() {
  const { can } = useAuth()
  const allowed = can('products') || can('inquiries')
  const [open, setOpen] = useState(false)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const rootRef = useRef<HTMLDivElement>(null)
  const query = useQuery({
    queryKey: ['admin', 'notifications'],
    queryFn: notificationsApi.get,
    enabled: allowed,
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  })

  useEffect(() => {
    if (!open) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false)
        buttonRef.current?.focus()
      }
    }
    const onPointerDown = (event: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) setOpen(false)
    }
    document.addEventListener('keydown', onKeyDown)
    document.addEventListener('mousedown', onPointerDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.removeEventListener('mousedown', onPointerDown)
    }
  }, [open])

  const data = query.data
  if (!allowed || !data) return null
  const groups = [data.expired, data.expiringSoon, data.lowStock, data.followUpsDue]
  if (groups.every((g) => g === null)) return null

  const rows = [
    data.expired ? { key: 'expired', to: '/admin/products?expiry=expired', text: `${plural(data.expired, 'batch', 'batches')} expired` } : null,
    data.expiringSoon ? { key: 'soon', to: '/admin/products?expiry=soon', text: `${plural(data.expiringSoon, 'batch', 'batches')} expiring within ${data.expiryAlertDays} days` } : null,
    data.lowStock ? { key: 'low', to: '/admin/products?lowStock=1', text: `${plural(data.lowStock, 'product', 'products')} low on stock` } : null,
    data.followUpsDue ? { key: 'follow', to: '/admin/inquiries?followUp=due', text: `${plural(data.followUpsDue, 'follow-up', 'follow-ups')} due` } : null,
  ].filter((row): row is { key: string; to: string; text: string } => row !== null)
  const total = groups.reduce<number>((sum, g) => sum + (g ?? 0), 0)

  return (
    <div className="bell" ref={rootRef}>
      <button
        ref={buttonRef}
        type="button"
        className="bell__button"
        aria-expanded={open}
        aria-controls="notifications-panel"
        aria-label={total > 0 ? `Notifications, ${plural(total, 'alert', 'alerts')}` : 'Notifications'}
        title="Notifications"
        onClick={() => setOpen((o) => !o)}
      >
        <BellIcon />
        {total > 0 && <span className="bell__badge" aria-hidden="true">{total > 99 ? '99+' : total}</span>}
      </button>
      {open && (
        <div id="notifications-panel" className="bell__panel" role="region" aria-label="Notifications">
          {rows.length === 0 ? (
            <p className="muted">You&apos;re all caught up.</p>
          ) : (
            <ul>
              {rows.map((row) => (
                <li key={row.key}>
                  <Link to={row.to} className="tap-link" onClick={() => setOpen(false)}>{row.text}</Link>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 4: Top bar and styles**

`AdminLayout.tsx`: wrap the right side of the top bar so the bell and the Menu button sit together on every size:

```tsx
        <div className="admin-topbar__actions">
          <NotificationBell />
          {!isDesktop && ( /* the existing Menu button, unchanged */ )}
        </div>
```
(import `NotificationBell` from `@/features/notifications`). `global.css`: `.admin-topbar__actions { display: flex; align-items: center; gap: 0.5rem; margin-left: auto; }`; `.bell { position: relative; }`; `.bell__button` 44px square matching `.admin-menu-button` (same border, radius, colour; `position: relative`); `.bell__badge` a small round badge at the button's top-right (min-width 1.25rem, height 1.25rem, font 0.75rem, bold, background the danger colour, white text); `.bell__panel` absolutely positioned under the button, right-aligned, `min-width: 18rem`, white card with border, radius and shadow like the date picker popup, `z-index` above the page and below the drawer backdrop, list items 44px tall with padding; under 640px `.bell__panel { position: fixed; left: 0.5rem; right: 0.5rem; top: <topbar height>; }` so it is a full-width sheet. Match the existing topbar colours (the bar is dark green: the button inherits the Menu button's look).

`shared/test/auth.ts`: so existing admin tests do not hit an unmocked route, add to the object `signedIn` returns:

```ts
    'GET /api/notifications': () => ({ expired: 0, expiringSoon: 0, lowStock: 0, followUpsDue: 0, expiryAlertDays: 90 }),
```
(only if `mockApi` rejects unmocked routes; check by running the suite). In `AdminLayout`'s test add: the bell appears for Staff (products and inquiries), is absent for an Investor (neither permission), and shows next to the Menu button at a narrow width.

- [ ] **Step 5: Counts refresh after changes**

Run: `grep -rn "invalidateQueries" frontend/src --include=*.tsx --include=*.ts | grep -v test`. Each mutation that changes stock, products, sales, inquiries, notes, follow-ups or batches must invalidate `['admin']` (which prefixes `['admin','notifications']`). For any that invalidates only a narrower key (for example `['admin', 'inquiries']`) add `queryClient.invalidateQueries({ queryKey: ['admin', 'notifications'] })` beside it.

- [ ] **Step 6: Run and commit**

Run: `cd frontend && npx tsc -b && npx eslint src && npx vitest run`
Expected: PASS (full suite; run it on an idle machine).

```bash
git add frontend && git commit -m "feat(layout): notification bell with expiry, low stock and follow-up alerts" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 11: Docs, manual test plan and final verification

**Files:**
- Modify: `README.md`, `docs/architecture/backend.md`, `docs/architecture/frontend.md`, `docs/testing/phase1-manual-test-plan.md`

- [ ] **Step 1: README and architecture docs**

README: in the features list add batches and expiry (opt-in per product, receive by lot and expiry date, soonest-expiring sold first, expired never sold, dashboard cards and write-off, the two settings with defaults, the notification bell with its four groups and the permissions each needs, `GET /api/notifications`). `docs/architecture/backend.md`: the new tables and the `BatchId` dimension of the ledger; the invariant (batches of a tracked product add up to stock on hand); FEFO allocation and `SaleLineAllocation`; `ExpiryRules` as the single definition; the new routes; why notifications live outside `/api/admin`. `docs/architecture/frontend.md`: the `notifications` slice, the URL-driven Products filters, the stock panel's batch UI.

- [ ] **Step 2: Manual test plan**

Add a section "Batches, expiry alerts and the bell" with stable ids `EX1` to `EX14` in the same table format as the existing sections (Steps / Expected / Result columns): EX1 turn tracking on for a product with stock (OPENING batch, same on hand); EX2 receive a new lot (batch appears, expiry badge); EX3 same lot different expiry (refused); EX4 damaged movement needs a batch and cannot overdraw it; EX5 a sale takes the soonest-expiring lot first (stock panel balances); EX6 an expired lot is skipped and a sale that needs it fails with the unexpired-stock message; EX7 void returns units to the same lots; EX8 dashboard Expired and Expiring soon cards and list; EX9 Write off an expired lot (confirm, cancel, then the lot disappears from the list); EX10 change **Expiry alert days** in System Config and watch the list change; EX11 bell badge and panel rows, links land on the filtered Products page and the follow-ups list; EX12 bell hidden for Investor, partial for a role with only Inquiries; EX13 bell on a phone (sheet under the top bar, Escape or tap outside closes); EX14 turning tracking off is refused while a lot has stock.

- [ ] **Step 3: Full verification**

1. Stop the dev API preview, then `cd backend && dotnet build -v q 2>&1 | tail -3`.
2. `dotnet test tests/MedicalDepot.Application.Tests --no-build` and `dotnet test tests/MedicalDepot.Architecture.Tests --no-build` (use the real project names under `backend/tests`).
3. `dotnet test tests/MedicalDepot.Api.Tests --no-build -- xUnit.ParallelizeTestCollections=false` (about 25 minutes; run in the background). Expected: all pass. If a test fails with a database connection error, rerun that class alone before investigating.
4. `cd frontend && npx tsc -b && npx eslint src && npx vitest run` on an idle machine. Expected: 0 type errors, 0 lint errors, all tests pass.
5. Restart the API preview (with the demo database so the demo batches exist: delete the development database or clear products first if the seeder skips because products already exist) and in the browser check: dashboard cards and list, write off, the stock panel, a sale across two lots, the bell at desktop and 375px width, and that no page scrolls sideways.

- [ ] **Step 4: Commit**

```bash
git add README.md docs && git commit -m "docs: batches, expiry alerts and the notification bell" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

Then stop: do not merge or push. Report the branch name, the commits, the test results and anything not verified.
