# Notification Read State Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the admin bell from four live counts into one notification per item (expired lot, expiring lot, low-stock product, due follow-up) with a per-person read state: unread rows are shaded, **Mark all as read** works, a read notification lingers for `notification_read_retention_hours` (default 48) and then goes away, and an empty bell says "No new notifications" under a slashed-eye icon.

**Architecture:** Notifications stay derived live (no notifications table, no background job): an internal `NotificationFeed` builds the live set from `ExpiryRules.FlaggedAsync`, the low-stock sum and `InquiryQueries.DueOn`, keyed `(kind, subjectId)` and limited to the kinds the caller's permissions cover. The only new data is a `NotificationReads` table (`UserId`, `Kind`, `SubjectId`, `ReadAt`). `GetNotifications` joins the two, hides records older than the retention, deletes records whose problem cleared, orders and caps the list; `MarkNotificationsRead` and `MarkAllNotificationsRead` insert records (never moving an existing `ReadAt`, tolerating a racing duplicate). The front end composes the sentences from the numbers the server sends, updates the cache optimistically on read, and the System Config save refreshes the bell.

**Tech Stack:** ASP.NET Core .NET 10 (Clean Architecture), EF Core + PostgreSQL, xUnit (`MedicalDepot.Api.Tests` use a real Postgres, one database per test class), React 19 + TypeScript + Vite, TanStack Query, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-19-notification-read-state-design.md` (decision numbers below, such as "D5", refer to it). Read it before starting any task; it is the authority when this plan and the spec disagree.

## Global Constraints

- **Branch and commits.** Work on `feature/notification-read-state`. Commit after each task; never push, never merge, never switch branches.
- **Commit trailer** on every commit: `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- **Stop the dev API server first.** A running dev API (the preview server, or `dotnet run` of `MedicalDepot.Api`) locks the Api dlls: stop it before every `dotnet build` or `dotnet test` of the Api project, and restart it only after the task's tests pass.
- **Kinds and keys (D2).** A notification is `(kind, subjectId)` with exactly these kinds: `batch-expired` (subject: batch id), `batch-soon` (batch id), `low-stock` (product id), `follow-up` (inquiry id). `batch-*` and `low-stock` need `products`; `follow-up` needs `inquiries`. Definitions are the existing ones: `ExpiryRules.FlaggedAsync` (expired = expiry date before today; soon = today to today + `expiry_alert_days`), low stock = on hand at or below `ReorderLevel`, `Inquiries.DueOn(today)`.
- **Read state is per person (D3).** Record `(UserId, Kind, SubjectId, ReadAt)`; `UserId` is `CurrentUser.Id` (a string, the `sub` claim).
- **Visibility (D4).** No record: shown, unread. Record with `ReadAt > now - N hours` (N = `notification_read_retention_hours`): shown, read. Otherwise hidden, and it stays hidden while the problem lasts (the record is kept). The setting is applied when the list is built.
- **Housekeeping (D5).** When the list is built, the user's records of kinds they may see whose `(kind, subject)` is not live are deleted; a concurrent delete of the same rows is ignored.
- **Marking read (D6).** Both calls are for the signed-in user only, idempotent, ignore items not currently live and permitted, never move an existing `ReadAt`, and treat a unique-key clash as already read. **Neither is audited.**
- **Setting (D7).** `notification_read_retention_hours`, Integer, default `48`, range 1 to 720, remarks exactly `How many hours a notification you have read stays in the bell before it is removed.` This makes **11** built-in settings. Saving settings refreshes the bell right away.
- **Order and size (D8).** Unread first, then read; within each by kind (expired, expiring soon, low stock, follow-up); expired and soon by expiry date ascending; low stock by units on hand ascending then name; follow-ups by follow-up date ascending. At most **50** items; `UnreadCount` and `TotalCount` count everything.
- **Texts and links (D9), composed in the front end; the server sends numbers, not sentences:** `batch-expired` "{Product}: lot {Lot} expired {n} day(s) ago"; `batch-soon` "{Product}: lot {Lot} expires in {n} day(s)" ("expires today" at 0); `low-stock` "{Product}: {q} left (reorder at {r})" or "{Product}: out of stock" at 0; `follow-up` "Call back {Customer}, due today" or "Call back {Customer}, {n} day(s) overdue". Lot and low-stock rows link to `/admin/products/{productId}`; follow-ups to `/admin/inquiries?followUp=due`.
- **Bell UI (D10).** Badge = unread count only (hidden at 0, "99+" above 99). Button label "Notifications, N unread" or "Notifications". Panel header: title "Notifications" and a **Mark all as read** text button, disabled at 0 unread. Unread rows shaded (tint, bolder text, dot). Clicking a row marks it read (list updates before the server answers) and follows its link. Empty: slashed-eye icon and "No new notifications". The list scrolls inside the panel; the phone sheet keeps its width rules. The bell still hides without `products` and `inquiries`, still refreshes every 60 s and on window focus.
- **API (D11).** `GET /api/notifications` -> `{ items, unreadCount, totalCount }`; `POST /api/notifications/read` `{ items: [{ kind, subjectId }] }` (1 to 100 items) -> 204; `POST /api/notifications/read-all` -> 204. All outside `/api/admin`, sign-in only. Unknown kind, empty or oversized list -> 400 (the usual validation shape).
- **Data.** Table `NotificationReads`: `UserId` text, `Kind` text up to 20, `SubjectId` uuid, `ReadAt` timestamptz, primary key (`UserId`, `Kind`, `SubjectId`), no foreign keys. Migration `AddNotificationReads`.
- **EF rules.** Read-only queries use `AsNoTracking()`. The Application project uses only `Microsoft.EntityFrameworkCore` (never EF Core Relational: no `ExecuteDeleteAsync` in Application code; tests may use it).
- **Running tests.** Api tests: one class at a time with `--filter`; the full serial run (`dotnet test --no-build -- xUnit.ParallelizeTestCollections=false`) only in Task 4 (the Api project alone takes about 11 minutes). Frontend: `cd frontend && npx tsc -b && npx eslint src && npx vitest run <path>`.
- **Style.** Comments say why, not what; use cases are sealed classes with `ExecuteAsync` returning `Result<T>`; endpoints are thin; follow the surrounding code.

## File Structure

Backend (new): `Domain/Notifications/{NotificationRead,NotificationKinds}.cs`, `Application/Notifications/{NotificationDtos,NotificationFeed,MarkNotificationsRead,MarkAllNotificationsRead}.cs`, migration `<timestamp>_AddNotificationReads`.
Backend (changed): `Domain/Settings/SettingDefinitions.cs`, `Application/Abstractions/IAppDbContext.cs`, `Application/Notifications/GetNotifications.cs`, `Application/DependencyInjection.cs`, `Infrastructure/Persistence/AppDbContext.cs` (+ model snapshot), `Api/Endpoints/NotificationEndpoints.cs`.
Backend tests: new `Api.Tests/{NotificationSettingsTests,NotificationReadTests}.cs`; rewritten `Api.Tests/NotificationsTests.cs`; changed `Api.Tests/{SystemSettingsTests,SettingsRenameMigrationTests,AuditWriteRouteGuardTests,BatchSupport}.cs`, `Architecture.Tests/AuditGuardTests.cs`, `Application.Tests/UseCases/Fakes.cs`.
Frontend (new): `features/notifications/format.ts`. Frontend (changed): `features/notifications/{types.ts,api.ts,NotificationBell.tsx,NotificationBell.test.tsx}`, `features/settings/{SystemConfigPage.tsx,SystemConfigPage.test.tsx}`, `app/layouts/AdminLayout.test.tsx`, `shared/test/auth.ts`, `shared/styles/global.css`.
Docs: `README.md`, `docs/architecture/{backend,frontend}.md`, `docs/testing/phase1-manual-test-plan.md`.

---

### Task 1: Data and setting

**Files:**
- Create: `backend/src/MedicalDepot.Domain/Notifications/NotificationRead.cs`, `backend/src/MedicalDepot.Domain/Notifications/NotificationKinds.cs`
- Modify: `backend/src/MedicalDepot.Domain/Settings/SettingDefinitions.cs` (`SettingNames` and `SettingDefinitions.All`)
- Modify: `backend/src/MedicalDepot.Application/Abstractions/IAppDbContext.cs`, `backend/src/MedicalDepot.Infrastructure/Persistence/AppDbContext.cs`
- Create (generated): `backend/src/MedicalDepot.Infrastructure/Persistence/Migrations/<timestamp>_AddNotificationReads.cs` (+ `.Designer.cs`, `AppDbContextModelSnapshot.cs` update)
- Modify: `backend/tests/MedicalDepot.Application.Tests/UseCases/Fakes.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/SystemSettingsTests.cs`, `backend/tests/MedicalDepot.Api.Tests/SettingsRenameMigrationTests.cs`, create `backend/tests/MedicalDepot.Api.Tests/NotificationSettingsTests.cs`

**Interfaces:**
- Consumes: nothing new.
- Produces: `MedicalDepot.Domain.Notifications.NotificationRead { string UserId; string Kind; Guid SubjectId; DateTimeOffset ReadAt }`; `MedicalDepot.Domain.Notifications.NotificationKinds` with `const string BatchExpired = "batch-expired"`, `BatchSoon = "batch-soon"`, `LowStock = "low-stock"`, `FollowUp = "follow-up"` and `IReadOnlyList<string> All` (display order); `MedicalDepot.Domain.Settings.SettingNames.NotificationReadRetentionHours = "notification_read_retention_hours"`; `IAppDbContext.NotificationReads` (`DbSet<NotificationRead>`).

- [ ] **Step 1: Write the failing tests**

In `SystemSettingsTests.cs`, in `The_list_contains_the_built_ins_with_their_defaults_ordered_by_name`, change `Assert.Equal(10, SettingDefinitions.All.Count);` to:

```csharp
        Assert.Equal(11, SettingDefinitions.All.Count);
```

and add as the last line of `The_built_in_defaults_are_the_documented_ones`:

```csharp
        Assert.Equal(("48", 1m, 720m), defaults["notification_read_retention_hours"]);
```

In `SettingsRenameMigrationTests.cs` replace the two lines at about line 80 to 82:

```csharp
        // Settings added after the rename (report_range_days, the expiry ones, the notification one) are seeded at startup, not by this migration.
        var addedLater = new[]
        {
            SettingNames.ReportRangeDays, SettingNames.ExpiryAlertDays, SettingNames.DashboardExpiryListSize,
            SettingNames.NotificationReadRetentionHours,
        };
```

Create `NotificationSettingsTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The read-retention setting, and the table that stores what each person has read.</summary>
public class NotificationSettingsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Remarks = "How many hours a notification you have read stays in the bell before it is removed.";

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("48", true)]
    [InlineData("720", true)]
    [InlineData("721", false)]
    [InlineData("1.5", false)]
    [InlineData("abc", false)]
    public void The_retention_hours_must_be_a_whole_number_from_1_to_720(string value, bool valid)
    {
        var definition = SettingDefinitions.Find(SettingNames.NotificationReadRetentionHours)!;

        Assert.Equal(valid, definition.TryNormalize(value, out _, out var error));
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public async Task The_retention_setting_is_seeded_with_48_and_saves_only_inside_its_range()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var row = await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours);
        Assert.Equal("48", row.Value);
        Assert.Equal(Remarks, row.Remarks);

        var tooBig = await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(row.Id, "721", row.Remarks));
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.StatusCode);
        Assert.Equal(["Enter a whole number from 1 to 720."], (await SettingsApi.ErrorsAsync(tooBig))["items[0].value"]);

        var restore = await SettingsApi.OverrideAsync(superAdmin, SettingNames.NotificationReadRetentionHours, "720");
        Assert.Equal("720", (await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours)).Value);
        await restore.DisposeAsync();
        Assert.Equal("48", (await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours)).Value);
    }

    [Fact]
    public async Task A_read_record_is_stored_once_per_user_kind_and_subject()
    {
        var subject = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        await factory.WithDbAsync(async db =>
        {
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at });
            db.NotificationReads.Add(new NotificationRead { UserId = "u2", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at });
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.BatchSoon, SubjectId = subject, ReadAt = at });
            await db.SaveChangesAsync();
        });

        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => factory.WithDbAsync(async db =>
        {
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at.AddHours(1) });
            await db.SaveChangesAsync();
        }));

        Assert.True(DbErrors.IsUniqueViolation(duplicate));
        Assert.Equal(3, await factory.WithDbAsync(db => db.NotificationReads.CountAsync(r => r.SubjectId == subject)));
    }
}
```

- [ ] **Step 2: Run to verify failure**

Stop the dev API server. Run: `cd backend && dotnet build -v q 2>&1 | tail -5`
Expected: FAIL to compile: `'SettingNames' does not contain a definition for 'NotificationReadRetentionHours'` and `The type or namespace name 'Notifications' does not exist in the namespace 'MedicalDepot.Domain'`.

- [ ] **Step 3: Domain types and the setting**

`backend/src/MedicalDepot.Domain/Notifications/NotificationKinds.cs`:

```csharp
namespace MedicalDepot.Domain.Notifications;

/// <summary>
/// The kinds of bell notification, as sent on the wire and stored in <see cref="NotificationRead.Kind"/> (at most 20 characters).
/// A notification is a kind plus the id of its subject: a batch, a product or an inquiry.
/// </summary>
public static class NotificationKinds
{
    /// <summary>A batch with stock whose expiry date is before today. Subject: the batch.</summary>
    public const string BatchExpired = "batch-expired";

    /// <summary>A batch with stock that expires from today to today plus the alert days. Subject: the batch.</summary>
    public const string BatchSoon = "batch-soon";

    /// <summary>A product whose stock on hand is at or below its reorder level. Subject: the product.</summary>
    public const string LowStock = "low-stock";

    /// <summary>An inquiry due for a call back (follow-up date today or earlier, not Closed). Subject: the inquiry.</summary>
    public const string FollowUp = "follow-up";

    /// <summary>Every kind, in the bell's display order.</summary>
    public static readonly IReadOnlyList<string> All = [BatchExpired, BatchSoon, LowStock, FollowUp];
}
```

`backend/src/MedicalDepot.Domain/Notifications/NotificationRead.cs`:

```csharp
namespace MedicalDepot.Domain.Notifications;

/// <summary>
/// One person has read one notification. Notifications themselves are derived live and never stored; this record is the only
/// state. It is removed when the notification's problem clears, so a recurrence shows as unread again. No foreign keys: the
/// user id is an identity string (users are deactivated, never deleted) and the subject may be a batch, a product or an inquiry.
/// </summary>
public class NotificationRead
{
    public string UserId { get; set; } = "";
    public string Kind { get; set; } = "";
    public Guid SubjectId { get; set; }

    /// <summary>When it was first read; reading it again never moves it, so its retention is not extended.</summary>
    public DateTimeOffset ReadAt { get; set; }
}
```

`SettingDefinitions.cs`: add to `SettingNames` after `DashboardExpiryListSize`:

```csharp
    public const string NotificationReadRetentionHours = "notification_read_retention_hours";
```

and append to `SettingDefinitions.All` after the `DashboardExpiryListSize` entry:

```csharp
        new(SettingNames.NotificationReadRetentionHours, "48", SettingKind.Integer, 1, 720,
            "How many hours a notification you have read stays in the bell before it is removed."),
```

- [ ] **Step 4: EF mapping and the test fake**

`IAppDbContext.cs`: add `using MedicalDepot.Domain.Notifications;` and, after `DbSet<AuditEntry> AuditEntries { get; }`:

```csharp
    DbSet<NotificationRead> NotificationReads { get; }
```

`AppDbContext.cs`: add `using MedicalDepot.Domain.Notifications;`, the property after `AuditEntries`:

```csharp
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
```

and in `OnModelCreating`, after the `builder.Entity<AuditEntry>(...)` block:

```csharp
        builder.Entity<NotificationRead>(e =>
        {
            // One record per person and notification. No foreign keys (see NotificationRead): a stale record is harmless and
            // the bell's housekeeping removes it when its problem clears.
            e.HasKey(r => new { r.UserId, r.Kind, r.SubjectId });
            e.Property(r => r.UserId).IsRequired();
            e.Property(r => r.Kind).HasMaxLength(20).IsRequired();
        });
```

`backend/tests/MedicalDepot.Application.Tests/UseCases/Fakes.cs`: add `using MedicalDepot.Domain.Notifications;` and, after `public DbSet<AuditEntry> AuditEntries => Audit;`:

```csharp
    public DbSet<NotificationRead> NotificationReads => throw new NotSupportedException();
```

- [ ] **Step 5: Migration**

From the repo root (run `dotnet tool restore` first if `dotnet ef` is not found):
`dotnet ef migrations add AddNotificationReads --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`
then `dotnet ef migrations has-pending-model-changes --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`.

Expected: a new `backend/src/MedicalDepot.Infrastructure/Persistence/Migrations/<timestamp>_AddNotificationReads.cs` whose `Up` creates table `NotificationReads` with `UserId` (`text`, not null), `Kind` (`character varying(20)`, not null), `SubjectId` (`uuid`), `ReadAt` (`timestamp with time zone`) and `PK_NotificationReads` on (`UserId`, `Kind`, `SubjectId`), and whose `Down` drops it; the snapshot gains the entity. The second command prints "No changes have been made to the model since the last migration." If the files land outside `Persistence/Migrations`, delete them and rerun with `--output-dir Persistence/Migrations`.

- [ ] **Step 6: Run the tests**

Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then
`dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~NotificationSettingsTests|FullyQualifiedName~SystemSettingsTests|FullyQualifiedName~SettingsRenameMigrationTests|FullyQualifiedName~DatabaseTests"`
and `dotnet test tests/MedicalDepot.Application.Tests --no-build`.
Expected: build succeeds; all PASS.

- [ ] **Step 7: Commit**

```bash
git add backend
git commit -m "feat(notifications): read records table and read retention setting" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Back end behaviour (list, mark read, mark all read)

**Files:**
- Create: `backend/src/MedicalDepot.Application/Notifications/NotificationDtos.cs`, `NotificationFeed.cs`, `MarkNotificationsRead.cs`, `MarkAllNotificationsRead.cs`
- Modify (rewrite): `backend/src/MedicalDepot.Application/Notifications/GetNotifications.cs`
- Modify: `backend/src/MedicalDepot.Application/DependencyInjection.cs`, `backend/src/MedicalDepot.Api/Endpoints/NotificationEndpoints.cs`
- Test: rewrite `backend/tests/MedicalDepot.Api.Tests/NotificationsTests.cs`; create `backend/tests/MedicalDepot.Api.Tests/NotificationReadTests.cs`; modify `backend/tests/MedicalDepot.Api.Tests/BatchSupport.cs`, `backend/tests/MedicalDepot.Api.Tests/AuditWriteRouteGuardTests.cs`, `backend/tests/MedicalDepot.Architecture.Tests/AuditGuardTests.cs`

**Interfaces:**
- Consumes (Task 1): `NotificationRead`, `NotificationKinds.{BatchExpired,BatchSoon,LowStock,FollowUp,All}`, `SettingNames.NotificationReadRetentionHours`, `IAppDbContext.NotificationReads`.
- Consumes (existing): `ExpiryRules.Today(TimeProvider)`, `ExpiryRules.FlaggedAsync(IAppDbContext, DateOnly, int) : Task<List<FlaggedBatch>>` (`FlaggedBatch(BatchId, ProductId, ProductName, Sku, LotNumber, ExpiryDate, Quantity)`, soonest first), `InquiryQueries.DueOn(this IQueryable<Inquiry>, DateOnly)`, `IPermissionStore.Has(IEnumerable<string>, string)`, `DbErrors.IsUniqueViolation(DbUpdateException)`, `CurrentUser(string? Id, string? Username, string? Name, IReadOnlyList<string> Roles)`, `ResultHttp.ToOk`, `ResultHttp.ToHttp`.
- Produces (C#, namespace `MedicalDepot.Application.Notifications`):
  - `public record NotificationItem(string Kind, Guid SubjectId, bool Read, Guid? ProductId, string? ProductName, string? LotNumber, int? Days, int? Quantity, int? ReorderLevel, string? CustomerName)`
  - `public record NotificationsDto(IReadOnlyList<NotificationItem> Items, int UnreadCount, int TotalCount)`
  - `public record NotificationKey(string? Kind, Guid SubjectId)`; `public record NotificationReadRequest(IReadOnlyList<NotificationKey>? Items)`
  - `GetNotifications.ExecuteAsync(CurrentUser user) : Task<Result<NotificationsDto>>`, `GetNotifications.MaxItems = 50`
  - `MarkNotificationsRead.ExecuteAsync(NotificationReadRequest request, CurrentUser user) : Task<Result<bool>>`, `MarkNotificationsRead.MaxItems = 100`
  - `MarkAllNotificationsRead.ExecuteAsync(CurrentUser user) : Task<Result<bool>>`
- Produces (HTTP JSON, used by Task 3): `GET /api/notifications` -> `{ items: [{ kind, subjectId, read, productId, productName, lotNumber, days, quantity, reorderLevel, customerName }], unreadCount, totalCount }`; `POST /api/notifications/read` body `{ items: [{ kind, subjectId }] }` -> 204; `POST /api/notifications/read-all` -> 204. 400 errors keyed `items` ("Choose at least one notification.", "Mark at most 100 notifications at a time.") and `items[i].kind` ("Unknown notification kind.").
- Produces (test helper): `BatchSupport.SetFollowUpAsync(ApiFactory factory, Guid inquiryId, DateOnly date) : Task`.

- [ ] **Step 1: Test helper**

`BatchSupport.cs`: append inside the class (after `BalancesAsync`):

```csharp
    /// <summary>
    /// Gives an inquiry a follow-up date straight in the database: the API refuses a past date, and an overdue follow-up is what
    /// the notification tests need.
    /// </summary>
    public static Task SetFollowUpAsync(ApiFactory factory, Guid inquiryId, DateOnly date) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.FollowUpOn, (DateOnly?)date)));
```

- [ ] **Step 2: Rewrite `NotificationsTests.cs` (the list's shape and permissions)**

Replace the whole file:

```csharp
using System.Net;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Notifications;

namespace MedicalDepot.Api.Tests;

/// <summary>The bell's list: who sees which kinds, and the numbers each item carries (the front end writes the sentence).</summary>
public class NotificationsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    private static async Task<NotificationsDto> GetAsync(HttpClient client) =>
        await (await client.GetAsync("/api/notifications")).ReadAsAsync<NotificationsDto>();

    [Fact]
    public async Task Anonymous_callers_get_401_on_every_notification_route()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostJsonAsync("/api/notifications/read",
            new { items = new[] { new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/notifications/read-all", null)).StatusCode);
    }

    [Fact]
    public async Task Each_item_carries_the_numbers_its_text_needs()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff); // reorder level 10
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "OLD", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(staff, product.Id, 3, "TODAY", Today);
        await BatchSupport.ReceiveAsync(staff, product.Id, 2, "SOON", Today.AddDays(5));
        var batches = await BatchSupport.BatchesAsync(staff, product.Id);
        var old = batches.Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-3));
        var todayId = batches.Single(b => b.LotNumber == "TODAY").Id;
        var soonId = batches.Single(b => b.LotNumber == "SOON").Id;
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today.AddDays(-2));

        var list = await GetAsync(staff);

        Assert.Equal(new NotificationItem(NotificationKinds.BatchExpired, old.Id, false, product.Id, product.Name, "OLD", 3, 4, null, null),
            Assert.Single(list.Items, i => i.SubjectId == old.Id));
        Assert.Equal(new NotificationItem(NotificationKinds.BatchSoon, todayId, false, product.Id, product.Name, "TODAY", 0, 3, null, null),
            Assert.Single(list.Items, i => i.SubjectId == todayId));
        Assert.Equal(new NotificationItem(NotificationKinds.BatchSoon, soonId, false, product.Id, product.Name, "SOON", 5, 2, null, null),
            Assert.Single(list.Items, i => i.SubjectId == soonId));
        // 9 units on hand against a reorder level of 10.
        Assert.Equal(new NotificationItem(NotificationKinds.LowStock, product.Id, false, product.Id, product.Name, null, null, 9, 10, null),
            Assert.Single(list.Items, i => i.SubjectId == product.Id));
        Assert.Equal(new NotificationItem(NotificationKinds.FollowUp, inquiryId, false, null, null, null, 2, null, null, "Maria Santos"),
            Assert.Single(list.Items, i => i.SubjectId == inquiryId));
        Assert.Equal(list.Items.Count, list.TotalCount);
        Assert.Equal(list.TotalCount, list.UnreadCount);
    }

    [Fact]
    public async Task An_investor_gets_an_empty_list_and_an_inquiries_only_role_gets_only_follow_ups()
    {
        var investor = await GetAsync(await factory.ClientAsync(Roles.Investor));
        Assert.Empty(investor.Items);
        Assert.Equal(0, investor.UnreadCount);
        Assert.Equal(0, investor.TotalCount);

        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner); // no stock: low stock
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today);
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);

        var callBack = await GetAsync(await factory.ClientAsync(role));

        Assert.NotEmpty(callBack.Items);
        Assert.All(callBack.Items, i => Assert.Equal(NotificationKinds.FollowUp, i.Kind));
        Assert.Contains(callBack.Items, i => i.SubjectId == inquiryId && i.Days == 0 && i.CustomerName == "Maria Santos");
    }
}
```

- [ ] **Step 3: Create `NotificationReadTests.cs` (read state, retention, housekeeping, order, cap)**

```csharp
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Notifications;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The per-person read state of the bell (spec "Notification read state"). Every test reads as a fresh user, so read records
/// never leak between tests; items are found by their own subject ids because the class shares one database.
/// ReadAt is moved into the past straight in the database instead of freezing the clock.
/// </summary>
public class NotificationReadTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string ListUrl = "/api/notifications";
    private const string ReadUrl = "/api/notifications/read";
    private const string ReadAllUrl = "/api/notifications/read-all";
    private static DateOnly Today => BatchSupport.Today;

    /// <summary>A fresh, signed-in user of <paramref name="role"/> and their id.</summary>
    private async Task<(HttpClient Client, string UserId)> UserAsync(string role = Roles.Staff)
    {
        var username = await factory.CreateUserAsync(role);
        var client = factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (client, login.Id);
    }

    private static async Task<NotificationsDto> ListAsync(HttpClient client) =>
        await (await client.GetAsync(ListUrl)).ReadAsAsync<NotificationsDto>();

    private static async Task ReadAsync(HttpClient client, params (string Kind, Guid SubjectId)[] items)
    {
        var response = await client.PostJsonAsync(ReadUrl, new { items = items.Select(i => new { kind = i.Kind, subjectId = i.SubjectId }) });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static NotificationItem? Find(NotificationsDto list, string kind, Guid subjectId) =>
        list.Items.SingleOrDefault(i => i.Kind == kind && i.SubjectId == subjectId);

    /// <summary>A product with no stock and a reorder level of 10: a low-stock notification.</summary>
    private async Task<Guid> LowStockProductAsync()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var category = await TestData.CreateCategoryAsync(owner);
        return (await TestData.CreateProductAsync(owner, TestData.Product(category.Id))).Id;
    }

    private Task<List<NotificationRead>> RecordsAsync(string userId) =>
        factory.WithDbAsync(db => db.NotificationReads.AsNoTracking().Where(r => r.UserId == userId).ToListAsync());

    private Task SetReadAtAsync(string userId, Guid subjectId, DateTimeOffset at) =>
        factory.WithDbAsync(db => db.NotificationReads.Where(r => r.UserId == userId && r.SubjectId == subjectId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ReadAt, at)));

    private static async Task<string[]> ErrorsAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").GetProperty(field).EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Fact]
    public async Task A_new_item_is_unread_and_reading_it_marks_only_it_and_only_for_that_person()
    {
        var (alice, _) = await UserAsync();
        var (bob, _) = await UserAsync();
        var first = await LowStockProductAsync();
        var second = await LowStockProductAsync();
        var before = await ListAsync(alice);
        Assert.False(Find(before, NotificationKinds.LowStock, first)!.Read);
        Assert.Equal(before.TotalCount, before.UnreadCount); // a new user has read nothing

        await ReadAsync(alice, (NotificationKinds.LowStock, first));

        var after = await ListAsync(alice);
        Assert.True(Find(after, NotificationKinds.LowStock, first)!.Read);
        Assert.False(Find(after, NotificationKinds.LowStock, second)!.Read);
        Assert.Equal(before.UnreadCount - 1, after.UnreadCount);
        Assert.Equal(before.TotalCount, after.TotalCount);
        Assert.False(Find(await ListAsync(bob), NotificationKinds.LowStock, first)!.Read);
    }

    [Fact]
    public async Task A_read_item_stays_for_the_retention_hours_then_is_hidden_for_good()
    {
        var (alice, aliceId) = await UserAsync();
        var oldRead = await LowStockProductAsync();
        var newRead = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, oldRead), (NotificationKinds.LowStock, newRead));
        await SetReadAtAsync(aliceId, oldRead, DateTimeOffset.UtcNow.AddHours(-2));
        await SetReadAtAsync(aliceId, newRead, DateTimeOffset.UtcNow.AddMinutes(-30));
        Assert.True(Find(await ListAsync(alice), NotificationKinds.LowStock, oldRead)!.Read); // 2 hours is inside the default 48

        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        await using var restore = await SettingsApi.OverrideAsync(superAdmin, SettingNames.NotificationReadRetentionHours, "1");

        var hidden = await ListAsync(alice); // the new setting applies to what was already read
        Assert.Null(Find(hidden, NotificationKinds.LowStock, oldRead));
        Assert.True(Find(hidden, NotificationKinds.LowStock, newRead)!.Read); // 30 minutes is inside 1 hour
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);
        await ReadAsync(alice, (NotificationKinds.LowStock, oldRead));
        Assert.Null(Find(await ListAsync(alice), NotificationKinds.LowStock, oldRead)); // stays hidden while the problem lasts
        Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == oldRead); // the record is kept as the marker
    }

    [Fact]
    public async Task A_fixed_problem_disappears_with_its_record_and_a_recurrence_is_unread()
    {
        var (alice, aliceId) = await UserAsync();
        var readOne = await LowStockProductAsync();
        var unreadOne = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, readOne));

        await TestData.AddStockAsync(factory, readOne, 20); // above the reorder level of 10
        await TestData.AddStockAsync(factory, unreadOne, 20);
        var fixedList = await ListAsync(alice);

        Assert.Null(Find(fixedList, NotificationKinds.LowStock, readOne));
        Assert.Null(Find(fixedList, NotificationKinds.LowStock, unreadOne));
        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == readOne);

        await TestData.AddStockAsync(factory, readOne, -15, StockReason.Adjustment); // 5 left: low again
        var recurred = Find(await ListAsync(alice), NotificationKinds.LowStock, readOne);

        Assert.NotNull(recurred);
        Assert.False(recurred.Read);
        Assert.Equal(5, recurred.Quantity);
    }

    [Fact]
    public async Task Mark_all_marks_every_unread_item_the_user_may_see_and_nothing_else()
    {
        var product = await LowStockProductAsync();
        var (inquiryId, _) = await BatchSupport.InquiryForAsync(factory, product, 1);
        await BatchSupport.SetFollowUpAsync(factory, inquiryId, Today);
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);
        var (caller, callerId) = await UserAsync(role);
        var (staff, _) = await UserAsync();

        var response = await caller.PostAsync(ReadAllUrl, null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var records = await RecordsAsync(callerId);
        Assert.Contains(records, r => r.Kind == NotificationKinds.FollowUp && r.SubjectId == inquiryId);
        Assert.All(records, r => Assert.Equal(NotificationKinds.FollowUp, r.Kind));
        var list = await ListAsync(caller);
        Assert.Equal(0, list.UnreadCount);
        Assert.All(list.Items, i => Assert.True(i.Read));
        Assert.False(Find(await ListAsync(staff), NotificationKinds.FollowUp, inquiryId)!.Read); // per person
    }

    [Fact]
    public async Task Items_outside_the_users_permissions_or_not_live_are_ignored()
    {
        var product = await LowStockProductAsync();
        var role = await factory.CreateCustomRoleAsync(null, Permissions.Inquiries);
        var (caller, callerId) = await UserAsync(role);
        var (staff, staffId) = await UserAsync();

        await ReadAsync(caller, (NotificationKinds.LowStock, product)); // live, but not this user's to see
        await ReadAsync(staff, (NotificationKinds.BatchExpired, product), (NotificationKinds.FollowUp, Guid.NewGuid())); // not live

        Assert.Empty(await RecordsAsync(callerId));
        Assert.Empty(await RecordsAsync(staffId));
    }

    [Fact]
    public async Task Reading_again_keeps_the_first_ReadAt()
    {
        var (alice, aliceId) = await UserAsync();
        var product = await LowStockProductAsync();
        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        var first = DateTimeOffset.UtcNow.AddMinutes(-30);
        await SetReadAtAsync(aliceId, product, first);

        await ReadAsync(alice, (NotificationKinds.LowStock, product), (NotificationKinds.LowStock, product)); // a duplicate in one call too
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);

        var record = Assert.Single(await RecordsAsync(aliceId), r => r.SubjectId == product);
        Assert.True((record.ReadAt - first).Duration() < TimeSpan.FromMilliseconds(1), $"ReadAt moved to {record.ReadAt:O}");
    }

    [Fact]
    public async Task An_empty_oversized_or_unknown_kind_request_is_a_400()
    {
        var (alice, aliceId) = await UserAsync();

        var empty = await alice.PostJsonAsync(ReadUrl, new { items = Array.Empty<object>() });
        var missing = await alice.PostJsonAsync(ReadUrl, new { });
        var tooMany = await alice.PostJsonAsync(ReadUrl,
            new { items = Enumerable.Range(0, 101).Select(_ => new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() }) });
        var unknown = await alice.PostJsonAsync(ReadUrl, new
        {
            items = new[] { new { kind = NotificationKinds.LowStock, subjectId = Guid.NewGuid() }, new { kind = "sale", subjectId = Guid.NewGuid() } },
        });

        Assert.Equal(["Choose at least one notification."], await ErrorsAsync(empty, "items"));
        Assert.Equal(["Choose at least one notification."], await ErrorsAsync(missing, "items"));
        Assert.Equal(["Mark at most 100 notifications at a time."], await ErrorsAsync(tooMany, "items"));
        Assert.Equal(["Unknown notification kind."], await ErrorsAsync(unknown, "items[1].kind"));
        Assert.Empty(await RecordsAsync(aliceId));
    }

    [Fact]
    public async Task Unread_items_come_first_then_read_each_by_kind_and_then_by_urgency()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "E-OLD", Today.AddDays(30));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "E-NEW", Today.AddDays(31));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "S-LATE", Today.AddDays(20));
        await BatchSupport.ReceiveAsync(owner, product.Id, 1, "S-EARLY", Today.AddDays(3));
        var batches = await BatchSupport.BatchesAsync(owner, product.Id);
        Guid Id(string lot) => batches.Single(b => b.LotNumber == lot).Id;
        await BatchSupport.SetExpiryAsync(owner, product.Id, batches.Single(b => b.LotNumber == "E-OLD"), Today.AddDays(-9));
        await BatchSupport.SetExpiryAsync(owner, product.Id, batches.Single(b => b.LotNumber == "E-NEW"), Today.AddDays(-1));
        var (older, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        var (newer, _) = await BatchSupport.InquiryForAsync(factory, product.Id, 1);
        await BatchSupport.SetFollowUpAsync(factory, older, Today.AddDays(-4));
        await BatchSupport.SetFollowUpAsync(factory, newer, Today);
        var (alice, _) = await UserAsync();
        await ReadAsync(alice, (NotificationKinds.BatchSoon, Id("S-EARLY")));

        var list = await ListAsync(alice);

        var mine = new Dictionary<(string, Guid), string>
        {
            [(NotificationKinds.BatchExpired, Id("E-OLD"))] = "expired 9",
            [(NotificationKinds.BatchExpired, Id("E-NEW"))] = "expired 1",
            [(NotificationKinds.BatchSoon, Id("S-EARLY"))] = "soon 3 (read)",
            [(NotificationKinds.BatchSoon, Id("S-LATE"))] = "soon 20",
            [(NotificationKinds.LowStock, product.Id)] = "low",
            [(NotificationKinds.FollowUp, older)] = "follow-up 4",
            [(NotificationKinds.FollowUp, newer)] = "follow-up 0",
        };
        Assert.Equal(
            ["expired 9", "expired 1", "soon 20", "low", "follow-up 4", "follow-up 0", "soon 3 (read)"],
            list.Items.Where(i => mine.ContainsKey((i.Kind, i.SubjectId))).Select(i => mine[(i.Kind, i.SubjectId)]));
        // The whole list keeps the rule too: unread before read, and the kinds in order within each half.
        var rank = NotificationKinds.All.ToList();
        var keys = list.Items.Select(i => (i.Read ? 1 : 0, rank.IndexOf(i.Kind))).ToList();
        Assert.Equal(keys.Order(), keys);
    }

    [Fact]
    public async Task At_most_50_items_come_back_while_the_counts_cover_everything()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var category = await TestData.CreateCategoryAsync(owner);
        var ids = new List<Guid>();
        await factory.WithDbAsync(async db =>
        {
            for (var n = 0; n < 60; n++)
            {
                var sku = TestData.NewSku();
                var product = new Product
                {
                    Sku = sku, Name = $"Cap {sku}", Slug = sku.ToLowerInvariant(), CategoryId = category.Id,
                    ProductType = ProductType.Pharmacy, Price = 1m, CostPrice = 1m, ReorderLevel = 10,
                    CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
                };
                db.Products.Add(product);
                ids.Add(product.Id);
            }
            await db.SaveChangesAsync();
        });
        try
        {
            var (alice, _) = await UserAsync();

            var list = await ListAsync(alice);

            Assert.Equal(GetNotifications.MaxItems, list.Items.Count);
            Assert.True(list.TotalCount >= 60, $"TotalCount was {list.TotalCount}");
            Assert.Equal(list.TotalCount, list.UnreadCount);

            await ReadAsync(alice, (NotificationKinds.LowStock, ids[^1])); // past the first 50 is still readable
            var after = await ListAsync(alice);
            Assert.Equal(list.TotalCount, after.TotalCount);
            Assert.Equal(list.UnreadCount - 1, after.UnreadCount);
        }
        finally
        {
            // Sixty low-stock products would push the other tests' items past the cap.
            await factory.WithDbAsync(db => db.NotificationReads.Where(r => ids.Contains(r.SubjectId)).ExecuteDeleteAsync());
            await factory.WithDbAsync(db => db.Products.Where(p => ids.Contains(p.Id)).ExecuteDeleteAsync());
        }
    }

    [Fact]
    public async Task A_batch_that_passes_its_expiry_date_becomes_a_new_unread_item()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(owner);
        await BatchSupport.ReceiveAsync(owner, product.Id, 2, "TURN", Today.AddDays(5));
        var batch = (await BatchSupport.BatchesAsync(owner, product.Id)).Single();
        var (alice, aliceId) = await UserAsync();
        await ReadAsync(alice, (NotificationKinds.BatchSoon, batch.Id));
        Assert.True(Find(await ListAsync(alice), NotificationKinds.BatchSoon, batch.Id)!.Read);

        await BatchSupport.SetExpiryAsync(owner, product.Id, batch, Today.AddDays(-1));
        var list = await ListAsync(alice);

        Assert.Null(Find(list, NotificationKinds.BatchSoon, batch.Id));
        var expired = Find(list, NotificationKinds.BatchExpired, batch.Id);
        Assert.NotNull(expired);
        Assert.False(expired.Read);
        Assert.Equal(1, expired.Days);
        Assert.DoesNotContain(await RecordsAsync(aliceId), r => r.SubjectId == batch.Id); // the batch-soon record went with its problem
    }

    [Fact]
    public async Task Reading_is_not_audited()
    {
        var (alice, _) = await UserAsync();
        var product = await LowStockProductAsync();
        var before = await factory.WithDbAsync(db => db.AuditEntries.CountAsync());

        await ReadAsync(alice, (NotificationKinds.LowStock, product));
        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync(ReadAllUrl, null)).StatusCode);

        Assert.Equal(before, await factory.WithDbAsync(db => db.AuditEntries.CountAsync()));
    }
}
```

- [ ] **Step 4: Route guard and audit exemptions**

`AuditWriteRouteGuardTests.cs`: in `ExpectedWriteRoutes`, after the `"POST /api/inquiries",` entry add:

```csharp

        // Not audited either (MarkNotificationsRead and MarkAllNotificationsRead are exempt in AuditGuardTests): which
        // notifications a person has read is personal screen state, not a business change.
        "POST /api/notifications/read",
        "POST /api/notifications/read-all",
```

`backend/tests/MedicalDepot.Architecture.Tests/AuditGuardTests.cs`: change the comment `// The only use case allowed to write without an audit entry. Each entry needs a reason; adding one is a design decision.` to `// The use cases allowed to write without an audit entry. Each entry needs a reason; adding one is a design decision.` and add to `Exempt` after the `SubmitInquiry` entry:

```csharp
        // Which bell notifications a person has read is personal screen state, not a business change: nobody needs to know
        // who read what, and an entry per bell click would bury the real changes.
        ["MarkNotificationsRead"] = "personal screen state (notification read marks), not a business change",
        ["MarkAllNotificationsRead"] = "personal screen state (notification read marks), not a business change",
```

- [ ] **Step 5: Run to verify failure**

Stop the dev API server. Run: `cd backend && dotnet build -v q 2>&1 | tail -5`
Expected: FAIL to compile (`NotificationItem`, `GetNotifications.MaxItems` not found; `NotificationsDto` has no `Items`).

- [ ] **Step 6: DTOs and the feed**

`backend/src/MedicalDepot.Application/Notifications/NotificationDtos.cs`:

```csharp
namespace MedicalDepot.Application.Notifications;

/// <summary>
/// One bell notification. The server sends names and numbers, never a sentence; the front end writes the text. Days: for
/// batch-expired the days since expiry, for batch-soon the days left, for follow-up the days overdue (0 = due today).
/// Quantity: the lot's units for the batch kinds, units on hand for low-stock.
/// </summary>
public record NotificationItem(
    string Kind,
    Guid SubjectId,
    bool Read,
    Guid? ProductId,
    string? ProductName,
    string? LotNumber,
    int? Days,
    int? Quantity,
    int? ReorderLevel,
    string? CustomerName);

/// <summary>The bell: at most <see cref="GetNotifications.MaxItems"/> items, while both counts cover every shown item.</summary>
public record NotificationsDto(IReadOnlyList<NotificationItem> Items, int UnreadCount, int TotalCount);

public record NotificationKey(string? Kind, Guid SubjectId);

public record NotificationReadRequest(IReadOnlyList<NotificationKey>? Items);
```

`backend/src/MedicalDepot.Application/Notifications/NotificationFeed.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// What the bell is made of, shared by the list and the two read calls: the live notifications (derived from batches, stock and
/// inquiries with the same definitions as the dashboard and the Products filter) and the caller's read records.
/// </summary>
internal static class NotificationFeed
{
    /// <summary>The kinds the roles may see, in display order: the batch and stock kinds need products, follow-ups need inquiries.</summary>
    public static List<string> KindsFor(IPermissionStore permissions, IReadOnlyList<string> roles)
    {
        var kinds = new List<string>();
        if (permissions.Has(roles, Permissions.Products))
            kinds.AddRange([NotificationKinds.BatchExpired, NotificationKinds.BatchSoon, NotificationKinds.LowStock]);
        if (permissions.Has(roles, Permissions.Inquiries))
            kinds.Add(NotificationKinds.FollowUp);
        return kinds;
    }

    /// <summary>Every live notification of <paramref name="kinds"/>, unread, in display order: by kind, then each kind's own order.</summary>
    public static async Task<List<NotificationItem>> LiveAsync(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IReadOnlyCollection<string> kinds)
    {
        var today = ExpiryRules.Today(clock);
        var items = new List<NotificationItem>();

        if (kinds.Contains(NotificationKinds.BatchExpired) || kinds.Contains(NotificationKinds.BatchSoon))
        {
            // Soonest expiry first, so each batch kind is already in its order.
            var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
            if (kinds.Contains(NotificationKinds.BatchExpired))
                items.AddRange(flagged.Where(f => f.ExpiryDate < today)
                    .Select(f => BatchItem(NotificationKinds.BatchExpired, f, today.DayNumber - f.ExpiryDate.DayNumber)));
            if (kinds.Contains(NotificationKinds.BatchSoon))
                items.AddRange(flagged.Where(f => f.ExpiryDate >= today)
                    .Select(f => BatchItem(NotificationKinds.BatchSoon, f, f.ExpiryDate.DayNumber - today.DayNumber)));
        }

        if (kinds.Contains(NotificationKinds.LowStock))
        {
            var low = await (
                from p in db.Products.AsNoTracking()
                let onHand = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0
                where onHand <= p.ReorderLevel
                select new { p.Id, p.Name, OnHand = onHand, p.ReorderLevel })
                .ToListAsync();
            items.AddRange(low
                .OrderBy(p => p.OnHand).ThenBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id)
                .Select(p => new NotificationItem(NotificationKinds.LowStock, p.Id, false, p.Id, p.Name, null, null, p.OnHand, p.ReorderLevel, null)));
        }

        if (kinds.Contains(NotificationKinds.FollowUp))
        {
            var due = await db.Inquiries.AsNoTracking().DueOn(today)
                .Select(i => new { i.Id, i.CustomerName, FollowUpOn = i.FollowUpOn!.Value })
                .ToListAsync();
            items.AddRange(due
                .OrderBy(i => i.FollowUpOn).ThenBy(i => i.CustomerName, StringComparer.Ordinal).ThenBy(i => i.Id)
                .Select(i => new NotificationItem(
                    NotificationKinds.FollowUp, i.Id, false, null, null, null, today.DayNumber - i.FollowUpOn.DayNumber, null, null, i.CustomerName)));
        }

        return items;
    }

    private static NotificationItem BatchItem(string kind, FlaggedBatch batch, int days) =>
        new(kind, batch.BatchId, false, batch.ProductId, batch.ProductName, batch.LotNumber, days, batch.Quantity, null, null);

    /// <summary>The user's read records of <paramref name="kinds"/>, not tracked.</summary>
    public static Task<List<NotificationRead>> ReadsAsync(IAppDbContext db, string userId, IReadOnlyCollection<string> kinds) =>
        db.NotificationReads.AsNoTracking().Where(r => r.UserId == userId && kinds.Contains(r.Kind)).ToListAsync();

    /// <summary>
    /// Deletes records whose problem has cleared, so the notification disappears and a recurrence is unread. Best effort: if a
    /// concurrent list request deleted the same rows first, nothing is lost and the next request retries whatever is left.
    /// </summary>
    public static async Task ForgetClearedAsync(IAppDbContext db, IEnumerable<NotificationRead> cleared)
    {
        var rows = cleared.ToList();
        if (rows.Count == 0) return;
        db.NotificationReads.RemoveRange(rows);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request deleted them first.
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Stores a read record dated <paramref name="now"/> for each key. A key another request stored first (a second tab) is a
    /// unique-key clash: that notification is already read and its first ReadAt stands.
    /// </summary>
    public static async Task AddReadsAsync(IAppDbContext db, string userId, IEnumerable<(string Kind, Guid SubjectId)> keys, DateTimeOffset now)
    {
        var reads = keys.Select(k => new NotificationRead { UserId = userId, Kind = k.Kind, SubjectId = k.SubjectId, ReadAt = now }).ToList();
        if (reads.Count == 0) return;
        db.NotificationReads.AddRange(reads);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // The save was rolled back as a whole: store the rows one at a time so only the clashing ones are skipped.
            db.ChangeTracker.Clear();
            foreach (var read in reads)
            {
                db.NotificationReads.Add(read);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException one) when (DbErrors.IsUniqueViolation(one))
                {
                    // Already read.
                }
                db.ChangeTracker.Clear();
            }
        }
    }
}
```

- [ ] **Step 7: Rewrite `GetNotifications.cs`**

Replace the whole file:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// The admin bell: one notification per live problem the caller may open, each unread, read (inside the retention hours) or
/// hidden (read longer ago; it stays hidden while the problem lasts). It also deletes the caller's records of problems that
/// cleared, which is housekeeping of personal screen state, not a business change, so the "Get" (read) name is right for the
/// audit guard.
/// </summary>
public sealed class GetNotifications(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public const int MaxItems = 50;

    public async Task<Result<NotificationsDto>> ExecuteAsync(CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<NotificationsDto>.Unauthorized("Sign in again.");
        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        if (kinds.Count == 0) return new NotificationsDto([], 0, 0);

        var live = await NotificationFeed.LiveAsync(db, settings, clock, kinds);
        var reads = await NotificationFeed.ReadsAsync(db, user.Id, kinds);
        var liveKeys = live.Select(i => (i.Kind, i.SubjectId)).ToHashSet();
        await NotificationFeed.ForgetClearedAsync(db, reads.Where(r => !liveKeys.Contains((r.Kind, r.SubjectId))));

        var readAt = reads.ToDictionary(r => (r.Kind, r.SubjectId), r => r.ReadAt);
        var cutoff = clock.GetUtcNow().AddHours(-settings.GetInt(SettingNames.NotificationReadRetentionHours));
        var shown = live
            .Where(i => !readAt.TryGetValue((i.Kind, i.SubjectId), out var at) || at > cutoff)
            .Select(i => i with { Read = readAt.ContainsKey((i.Kind, i.SubjectId)) })
            .OrderBy(i => i.Read) // a stable sort: each half keeps the feed's kind order
            .ToList();
        return new NotificationsDto(shown.Take(MaxItems).ToList(), shown.Count(i => !i.Read), shown.Count);
    }
}
```

- [ ] **Step 8: The two read use cases**

`backend/src/MedicalDepot.Application/Notifications/MarkNotificationsRead.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Notifications;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// Marks the given notifications read for the signed-in user. Not audited (exempt in AuditGuardTests): it is personal screen
/// state. An item that is not live and permitted for this user right now is ignored, and an item already read keeps its first
/// ReadAt, so reading again never extends its retention.
/// </summary>
public sealed class MarkNotificationsRead(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public const int MaxItems = 100;

    public async Task<Result<bool>> ExecuteAsync(NotificationReadRequest request, CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<bool>.Unauthorized("Sign in again.");
        var items = request.Items ?? [];
        var errors = new ValidationErrors();
        if (items.Count == 0) errors.Add("items", "Choose at least one notification.");
        else if (items.Count > MaxItems) errors.Add("items", $"Mark at most {MaxItems} notifications at a time.");
        else
            for (var i = 0; i < items.Count; i++)
                if (items[i]?.Kind is not { } kind || !NotificationKinds.All.Contains(kind))
                    errors.Add($"items[{i}].kind", "Unknown notification kind.");
        if (errors.Any) return errors;

        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        var live = (await NotificationFeed.LiveAsync(db, settings, clock, kinds)).Select(i => (i.Kind, i.SubjectId)).ToHashSet();
        var read = (await NotificationFeed.ReadsAsync(db, user.Id, kinds)).Select(r => (r.Kind, r.SubjectId)).ToHashSet();
        var toAdd = items.Select(i => (Kind: i.Kind!, i.SubjectId)).Distinct().Where(k => live.Contains(k) && !read.Contains(k));
        await NotificationFeed.AddReadsAsync(db, user.Id, toAdd, clock.GetUtcNow());
        return true;
    }
}
```

`backend/src/MedicalDepot.Application/Notifications/MarkAllNotificationsRead.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// Marks every unread notification of the signed-in user read: all of them, not only the first 50 the list returns, because the
/// badge counts them all. Not audited (exempt in AuditGuardTests): it is personal screen state.
/// </summary>
public sealed class MarkAllNotificationsRead(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public async Task<Result<bool>> ExecuteAsync(CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<bool>.Unauthorized("Sign in again.");
        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        if (kinds.Count == 0) return true;

        var live = await NotificationFeed.LiveAsync(db, settings, clock, kinds);
        var read = (await NotificationFeed.ReadsAsync(db, user.Id, kinds)).Select(r => (r.Kind, r.SubjectId)).ToHashSet();
        var unread = live.Select(i => (i.Kind, i.SubjectId)).Where(k => !read.Contains(k));
        await NotificationFeed.AddReadsAsync(db, user.Id, unread, clock.GetUtcNow());
        return true;
    }
}
```

- [ ] **Step 9: Endpoints and DI**

Replace `backend/src/MedicalDepot.Api/Endpoints/NotificationEndpoints.cs`:

```csharp
using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Application.Notifications;

namespace MedicalDepot.Api.Endpoints;

public static class NotificationEndpoints
{
    /// <summary>
    /// Not under /api/admin: those routes each need exactly one module permission, and these only need a sign-in (each use case
    /// limits itself to the kinds the caller's permissions cover). The two POSTs are not audited: read marks are personal screen state.
    /// </summary>
    public static IEndpointRouteBuilder MapNotifications(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", Get).RequireAuthorization();
        app.MapPost("/api/notifications/read", MarkRead).RequireAuthorization();
        app.MapPost("/api/notifications/read-all", MarkAllRead).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Get(ClaimsPrincipal user, GetNotifications getNotifications) =>
        (await getNotifications.ExecuteAsync(user.ToCurrentUser())).ToOk();

    private static async Task<IResult> MarkRead(NotificationReadRequest request, ClaimsPrincipal user, MarkNotificationsRead markRead) =>
        (await markRead.ExecuteAsync(request, user.ToCurrentUser())).ToHttp(_ => Results.NoContent());

    private static async Task<IResult> MarkAllRead(ClaimsPrincipal user, MarkAllNotificationsRead markAllRead) =>
        (await markAllRead.ExecuteAsync(user.ToCurrentUser())).ToHttp(_ => Results.NoContent());
}
```

`DependencyInjection.cs`: remove `services.AddScoped<GetNotifications>();` from the "Catalog (admin)" group and add a group after "Dashboard":

```csharp
        // Notifications (the bell)
        services.AddScoped<GetNotifications>();
        services.AddScoped<MarkNotificationsRead>();
        services.AddScoped<MarkAllNotificationsRead>();
```

`Program.cs` already calls `app.MapNotifications();`; no change.

- [ ] **Step 10: Run the tests**

Stop the dev API server. Run: `cd backend && dotnet build -v q 2>&1 | tail -3` then
`dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~NotificationsTests|FullyQualifiedName~NotificationReadTests"`
then `dotnet test tests/MedicalDepot.Api.Tests --no-build --filter "FullyQualifiedName~AuditWriteRouteGuardTests|FullyQualifiedName~RbacMatrixTests|FullyQualifiedName~ExpiryAlertsTests|FullyQualifiedName~InquiryFollowUpDueTests"`
and `dotnet test tests/MedicalDepot.Architecture.Tests --no-build`.
Expected: all PASS. (`RbacMatrixTests.ExpectedAdminRoutes` lists only `/api/admin` routes, so it needs no change; it must still pass.)

- [ ] **Step 11: Commit**

```bash
git add backend
git commit -m "feat(notifications): one notification per item with per-person read state and mark all as read" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Front end (bell with read state, settings refresh)

**Files:**
- Create: `frontend/src/features/notifications/format.ts`
- Modify (rewrite): `frontend/src/features/notifications/types.ts`, `api.ts`, `NotificationBell.tsx`, `NotificationBell.test.tsx`
- Modify: `frontend/src/shared/test/auth.ts`, `frontend/src/shared/styles/global.css` (the `.bell*` block), `frontend/src/features/settings/SystemConfigPage.tsx`, `frontend/src/features/settings/SystemConfigPage.test.tsx`, `frontend/src/app/layouts/AdminLayout.test.tsx`

**Interfaces:**
- Consumes (Task 2, HTTP): `GET /api/notifications` -> `{ items: [{ kind, subjectId, read, productId, productName, lotNumber, days, quantity, reorderLevel, customerName }], unreadCount, totalCount }`; `POST /api/notifications/read` `{ items: [{ kind, subjectId }] }` -> 204; `POST /api/notifications/read-all` -> 204.
- Produces: `type NotificationKind = 'batch-expired' | 'batch-soon' | 'low-stock' | 'follow-up'`; `interface NotificationKey { kind: NotificationKind; subjectId: string }`; `interface NotificationItem extends NotificationKey { read; productId; productName; lotNumber; days; quantity; reorderLevel; customerName }`; `interface Notifications { items: NotificationItem[]; unreadCount: number; totalCount: number }`; `notificationsApi.get(): Promise<Notifications>`, `notificationsApi.markRead(items: NotificationKey[]): Promise<void>`, `notificationsApi.markAllRead(): Promise<void>`; `notificationText(item: NotificationItem): string`, `notificationLink(item: NotificationItem): string`; CSS classes `bell__item`, `bell__item--unread`, `bell__dot`, `bell__head`, `bell__mark-all`, `bell__empty`, `bell__empty-icon`, `bell__more`. The bell's query key stays `['admin', 'notifications']`.

- [ ] **Step 1: Types, API and the default test mock**

`frontend/src/features/notifications/types.ts` (replace):

```ts
export type NotificationKind = 'batch-expired' | 'batch-soon' | 'low-stock' | 'follow-up'

/** What identifies one notification: its kind and the id of its batch, product or inquiry. */
export interface NotificationKey {
  kind: NotificationKind
  subjectId: string
}

/**
 * One notification. The server sends numbers, not sentences (see format.ts). days: since expiry (batch-expired), left
 * (batch-soon) or overdue, 0 = due today (follow-up). quantity: the lot's units (batch kinds) or units on hand (low-stock).
 */
export interface NotificationItem extends NotificationKey {
  read: boolean
  productId: string | null
  productName: string | null
  lotNumber: string | null
  days: number | null
  quantity: number | null
  reorderLevel: number | null
  customerName: string | null
}

/** At most 50 items, unread first; both counts cover every notification, so the badge is always the true unread total. */
export interface Notifications {
  items: NotificationItem[]
  unreadCount: number
  totalCount: number
}
```

`frontend/src/features/notifications/api.ts` (replace):

```ts
import { api } from '@/shared/api/client'
import type { NotificationKey, Notifications } from './types'

export const notificationsApi = {
  get: () => api<Notifications>('/notifications'),
  markRead: (items: NotificationKey[]) => api<void>('/notifications/read', { method: 'POST', body: { items } }),
  markAllRead: () => api<void>('/notifications/read-all', { method: 'POST' }),
}
```

`frontend/src/shared/test/auth.ts`: replace the `'GET /api/notifications'` line with:

```ts
    'GET /api/notifications': () => ({ items: [], unreadCount: 0, totalCount: 0 }),
```

- [ ] **Step 2: Write the failing bell tests**

Replace `frontend/src/features/notifications/NotificationBell.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { NotificationBell } from './NotificationBell'
import type { NotificationItem, NotificationKey, Notifications } from './types'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const NOTIFICATIONS = 'GET /api/notifications'
const READ = 'POST /api/notifications/read'
const READ_ALL = 'POST /api/notifications/read-all'

const item = (overrides: Partial<NotificationItem> = {}): NotificationItem => ({
  kind: 'low-stock',
  subjectId: 'p3',
  read: false,
  productId: 'p3',
  productName: 'Vitamin C',
  lotNumber: null,
  days: null,
  quantity: 4,
  reorderLevel: 10,
  customerName: null,
  ...overrides,
})

const expired = item({ kind: 'batch-expired', subjectId: 'b1', productId: 'p1', productName: 'Paracetamol', lotNumber: 'PCM-1', days: 3, quantity: 40, reorderLevel: null })
const soon = item({ kind: 'batch-soon', subjectId: 'b2', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-9', days: 0, quantity: 20, reorderLevel: null })
const low = item({ kind: 'low-stock', subjectId: 'p3', productId: 'p3', productName: 'Vitamin C', quantity: 0, reorderLevel: 10 })
const followUp = item({
  kind: 'follow-up', subjectId: 'i1', read: true, productId: null, productName: null, quantity: null, reorderLevel: null, customerName: 'Maria Santos', days: 2,
})

function feed(items: NotificationItem[], overrides: Partial<Notifications> = {}): Notifications {
  return { items, unreadCount: items.filter((i) => !i.read).length, totalCount: items.length, ...overrides }
}

/** An in-memory bell API: GET answers the current list and the two POSTs mark items read the way the server does. */
function bellServer(initial: Notifications) {
  let data = initial
  const sameKey = (i: NotificationItem, k: NotificationKey) => i.kind === k.kind && i.subjectId === k.subjectId
  return {
    set: (next: Notifications) => {
      data = next
    },
    routes: {
      [NOTIFICATIONS]: () => data,
      [READ]: (request: MockRequest) => {
        const keys = (request.body as { items: NotificationKey[] }).items
        const items = data.items.map((i) => (keys.some((k) => sameKey(i, k)) ? { ...i, read: true } : i))
        data = { ...data, items, unreadCount: items.filter((i) => !i.read).length }
        return new Response(null, { status: 204 })
      },
      [READ_ALL]: () => {
        data = { ...data, items: data.items.map((i) => ({ ...i, read: true })), unreadCount: 0 }
        return new Response(null, { status: 204 })
      },
    },
  }
}

function renderBell(
  initial: Notifications = feed([expired, soon, low, followUp]),
  role: Parameters<typeof signedIn>[0] = 'Owner',
  extra: Parameters<typeof mockApi>[0] = {},
) {
  const server = bellServer(initial)
  const api = mockApi({ ...signedIn(role), ...server.routes, ...extra })
  renderRoute(
    <>
      <NotificationBell />
      <Link to="/elsewhere">Elsewhere</Link>
      <p>Page text</p>
    </>,
    { path: '*', url: '/' },
  )
  return { api, server }
}

const panel = () => screen.getByRole('region', { name: 'Notifications' })

afterEach(() => {
  vi.useRealTimers()
})

describe('NotificationBell button', () => {
  it('is named with the unread count and shows it as the badge', async () => {
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    expect(button).toHaveTextContent('3')
    expect(button).toHaveAttribute('type', 'button')
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveAttribute('aria-controls', 'notifications-panel')
  })

  it('caps the badge at 99+ while the name keeps the real count', async () => {
    renderBell(feed([expired], { unreadCount: 120, totalCount: 120 }))

    const button = await screen.findByRole('button', { name: 'Notifications, 120 unread' })

    expect(button).toHaveTextContent('99+')
    expect(button).not.toHaveTextContent('120')
  })

  it('has no badge and no count in its name when nothing is unread', async () => {
    renderBell(feed([followUp]))

    const button = await screen.findByRole('button', { name: 'Notifications' })

    expect(button.textContent).toBe('')
  })

  it('is not rendered, and asks for nothing, without the products or inquiries permission', async () => {
    const { api } = renderBell(feed([low]), 'Investor')

    await screen.findByText('Page text')
    await waitFor(() => expect(api.callsTo('GET /api/auth/me')).toHaveLength(1))

    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(0)
  })
})

describe('NotificationBell panel', () => {
  it('lists one row per notification, in the order sent, each linking to its page', async () => {
    const user = userEvent.setup()
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    await user.click(button)

    expect(button).toHaveAttribute('aria-expanded', 'true')
    expect(panel()).toHaveAttribute('id', 'notifications-panel')
    expect(within(panel()).getByRole('heading', { name: 'Notifications' })).toBeInTheDocument()
    expect(within(panel()).getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual([
      '/admin/products/p1',
      '/admin/products/p2',
      '/admin/products/p3',
      '/admin/inquiries?followUp=due',
    ])
    expect(screen.getByRole('link', { name: 'Paracetamol: lot PCM-1 expired 3 days ago (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-9 expires today (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' })).toBeInTheDocument()
  })

  it('uses the singular and the other wordings', async () => {
    const user = userEvent.setup()
    renderBell(
      feed([
        item({ kind: 'batch-expired', subjectId: 'b1', productId: 'p1', productName: 'Paracetamol', lotNumber: 'PCM-1', days: 1, read: true }),
        item({ kind: 'batch-soon', subjectId: 'b2', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-9', days: 1, read: true }),
        item({ kind: 'batch-soon', subjectId: 'b3', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-10', days: 30, read: true }),
        item({ kind: 'low-stock', subjectId: 'p3', productId: 'p3', productName: 'Vitamin C', quantity: 4, reorderLevel: 10, read: true }),
        item({ kind: 'follow-up', subjectId: 'i1', productId: null, productName: null, customerName: 'Juan Dela Cruz', days: 0, read: true }),
        item({ kind: 'follow-up', subjectId: 'i2', productId: null, productName: null, customerName: 'Ana Reyes', days: 1, read: true }),
      ]),
    )

    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    expect(screen.getByRole('link', { name: 'Paracetamol: lot PCM-1 expired 1 day ago' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-9 expires in 1 day' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-10 expires in 30 days' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Vitamin C: 4 left (reorder at 10)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Juan Dela Cruz, due today' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Ana Reyes, 1 day overdue' })).toBeInTheDocument()
  })

  it('shades unread rows and leaves read rows plain', async () => {
    const user = userEvent.setup()
    renderBell()

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    const unread = screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' }).closest('li')
    const read = screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' }).closest('li')
    expect(unread).toHaveClass('bell__item', 'bell__item--unread')
    expect(unread?.querySelector('.bell__dot')).not.toBeNull()
    expect(read).toHaveClass('bell__item')
    expect(read).not.toHaveClass('bell__item--unread')
  })

  it('marks a clicked row read at once, before the server answers, posts it and closes', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    const { api } = renderBell(undefined, 'Owner', {
      [READ]: () =>
        new Promise<Response>((resolve) => {
          answer = resolve
        }),
    })
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))
    const row = screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' })
    expect(row).toHaveAttribute('href', '/admin/products/p3')

    await user.click(row)

    expect(await screen.findByRole('button', { name: 'Notifications, 2 unread' })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo(READ)).toHaveLength(1)
    expect(api.callsTo(READ)[0].body).toEqual({ items: [{ kind: 'low-stock', subjectId: 'p3' }] })
    answer(new Response(null, { status: 204 }))
    await waitFor(() => expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2)) // synced with the server once it answered
  })

  it('shows a clicked row as read when the bell is opened again', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    await user.click(button)
    await user.click(screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' }))
    await waitFor(() => expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2))

    await user.click(button)

    expect(screen.getByRole('link', { name: 'Vitamin C: out of stock' }).closest('li')).not.toHaveClass('bell__item--unread')
    expect(button).toHaveAccessibleName('Notifications, 2 unread')
  })

  it('posts nothing for a row that is already read, and still follows it', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' }))

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo(READ)).toHaveLength(0)
  })

  it('Mark all as read marks every row read, clears the badge, calls the API once and keeps the panel open', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(screen.getByRole('button', { name: 'Mark all as read' }))

    expect(await screen.findByRole('button', { name: 'Notifications' })).toHaveAttribute('aria-expanded', 'true')
    expect(panel().querySelector('.bell__item--unread')).toBeNull()
    expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled()
    expect(api.callsTo(READ_ALL)).toHaveLength(1)
  })

  it('disables Mark all as read when nothing is unread', async () => {
    const user = userEvent.setup()
    const { api } = renderBell(feed([followUp]))
    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    const markAll = screen.getByRole('button', { name: 'Mark all as read' })
    expect(markAll).toBeDisabled()
    await user.click(markAll)
    expect(api.callsTo(READ_ALL)).toHaveLength(0)
  })

  it('says "No new notifications" under a slashed-eye icon when there is nothing', async () => {
    const user = userEvent.setup()
    renderBell(feed([]))

    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    expect(within(panel()).getByText('No new notifications')).toBeInTheDocument()
    expect(panel().querySelector('svg.bell__empty-icon')).not.toBeNull()
    expect(panel().querySelector('a')).toBeNull()
    expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled()
  })

  it('says how many it is not showing when the server capped the list', async () => {
    const user = userEvent.setup()
    const many = Array.from({ length: 50 }, (_, n) => item({ subjectId: `p${n}`, productId: `p${n}`, productName: `Product ${n}` }))
    renderBell(feed(many, { unreadCount: 75, totalCount: 75 }))

    await user.click(await screen.findByRole('button', { name: 'Notifications, 75 unread' }))

    expect(screen.getByText('Showing the first 50 of 75')).toBeInTheDocument()
    expect(within(panel()).getAllByRole('listitem')).toHaveLength(50)
  })

  it('has no such note when every notification is listed', async () => {
    const user = userEvent.setup()
    renderBell()

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    expect(screen.queryByText(/Showing the first/)).not.toBeInTheDocument()
  })

  it('closes on Escape and gives focus back to the bell', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    await user.click(button)

    await user.keyboard('{Escape}')

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveFocus()
  })

  it('closes when the user presses outside it, but not when pressing inside', async () => {
    const user = userEvent.setup()
    renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(panel())
    expect(panel()).toBeInTheDocument()

    await user.click(screen.getByText('Page text'))
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })

  it('closes when the bell is pressed again', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    await user.click(button)
    await user.click(button)

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })
})

describe('NotificationBell refresh', () => {
  it('asks again every 60 seconds and shows the new count', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    const { api, server } = renderBell(feed([low]))
    await screen.findByRole('button', { name: 'Notifications, 1 unread' })
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(1)

    server.set(feed([expired, soon, low]))
    await vi.advanceTimersByTimeAsync(60_000)

    expect(await screen.findByRole('button', { name: 'Notifications, 3 unread' })).toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2)
  })
})
```

In `frontend/src/app/layouts/AdminLayout.test.tsx`, in `describe('notification bell in the top bar', ...)` replace the `alerts` constant with:

```tsx
  const alerts = {
    'GET /api/notifications': () => ({
      items: [
        { kind: 'follow-up', subjectId: 'i1', read: false, productId: null, productName: null, lotNumber: null, days: 0, quantity: null, reorderLevel: null, customerName: 'Maria Santos' },
        { kind: 'low-stock', subjectId: 'p1', read: false, productId: 'p1', productName: 'Vitamin C', lotNumber: null, days: null, quantity: 0, reorderLevel: 10, customerName: null },
        { kind: 'low-stock', subjectId: 'p2', read: false, productId: 'p2', productName: 'Ibuprofen', lotNumber: null, days: null, quantity: 2, reorderLevel: 10, customerName: null },
      ],
      unreadCount: 3,
      totalCount: 3,
    }),
    'POST /api/notifications/read': () => new Response(null, { status: 204 }),
  }
```

replace every `'Notifications, 3 alerts'` in that `describe` with `'Notifications, 3 unread'`, and replace the last test of that `describe` with:

```tsx
  it('follows a row of the panel and closes it', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    const api = renderAdmin('Owner', '/admin', undefined, alerts)

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))
    await user.click(screen.getByRole('link', { name: 'Call back Maria Santos, due today (unread)' }))

    expect(screen.getByText('Inquiries page')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo('POST /api/notifications/read')).toHaveLength(1)
  })
```

In `frontend/src/features/settings/SystemConfigPage.test.tsx`, inside `describe('SystemConfigPage', ...)` after the test `'says "Saved 1 setting." for a single row'`, add:

```tsx
  it('refreshes the notification bell after a save, since a setting can change what it shows', async () => {
    const user = userEvent.setup()
    const api = mockApi(settingsServer().routes)
    await openPage()
    await waitFor(() => expect(api.callsTo('GET /api/notifications')).toHaveLength(1))

    await replace(user, valueInput('stock_history_rows'), '50')
    await user.click(save())

    expect(await screen.findByText('Saved 1 setting.')).toBeInTheDocument()
    await waitFor(() => expect(api.callsTo('GET /api/notifications')).toHaveLength(2))
  })
```

- [ ] **Step 3: Run to verify failure**

Run: `cd frontend && npx vitest run src/features/notifications src/app/layouts/AdminLayout.test.tsx src/features/settings/SystemConfigPage.test.tsx`
Expected: FAIL: the bell tests cannot find `'Notifications, 3 unread'` (the old bell reads the four counts and crashes on the new shape), the AdminLayout bell tests fail the same way, and the new System Config test times out waiting for a second `GET /api/notifications`.

- [ ] **Step 4: Texts and links**

`frontend/src/features/notifications/format.ts`:

```ts
import type { NotificationItem } from './types'

const days = (n: number) => `${n} ${n === 1 ? 'day' : 'days'}`

/** The row's sentence, written from the numbers the server sends. */
export function notificationText(item: NotificationItem): string {
  const product = item.productName ?? ''
  const lot = item.lotNumber ?? ''
  const n = item.days ?? 0
  switch (item.kind) {
    case 'batch-expired':
      return `${product}: lot ${lot} expired ${days(n)} ago`
    case 'batch-soon':
      return n === 0 ? `${product}: lot ${lot} expires today` : `${product}: lot ${lot} expires in ${days(n)}`
    case 'low-stock':
      return (item.quantity ?? 0) <= 0
        ? `${product}: out of stock`
        : `${product}: ${item.quantity ?? 0} left (reorder at ${item.reorderLevel ?? 0})`
    case 'follow-up':
      return `Call back ${item.customerName ?? ''}, ${n === 0 ? 'due today' : `${days(n)} overdue`}`
  }
}

/** Where a row goes: its product's page, or the inquiries due for a call (there is no single-inquiry page). */
export function notificationLink(item: NotificationItem): string {
  return item.kind === 'follow-up' ? '/admin/inquiries?followUp=due' : `/admin/products/${item.productId ?? ''}`
}
```

- [ ] **Step 5: The bell**

Replace `frontend/src/features/notifications/NotificationBell.tsx`:

```tsx
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { notificationsApi } from './api'
import { notificationLink, notificationText } from './format'
import type { NotificationItem, NotificationKey, Notifications } from './types'

const PANEL_ID = 'notifications-panel'
const NOTIFICATIONS_KEY = ['admin', 'notifications']

/** The bell icon (icon only: the button's aria-label names it). */
const BellIcon = () => (
  <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false">
    <path d="M6 9a6 6 0 0 1 12 0c0 5 2 6 2 6H4s2-1 2-6M10 19a2 2 0 0 0 4 0" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" fill="none" />
  </svg>
)

/** A slashed eye for the empty panel (decoration: the text next to it says it). */
const EyeOffIcon = () => (
  <svg className="bell__empty-icon" viewBox="0 0 24 24" width="32" height="32" aria-hidden="true" focusable="false">
    <path
      d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19m-6.72-1.07a3 3 0 1 1-4.24-4.24M1 1l22 22"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      fill="none"
    />
  </svg>
)

const sameItem = (item: NotificationItem, key: NotificationKey) => item.kind === key.kind && item.subjectId === key.subjectId

/** The list as the server will answer once one item is read, so the row and the badge change before it does. */
function withRead(data: Notifications, key: NotificationKey): Notifications {
  const target = data.items.find((item) => sameItem(item, key))
  if (!target || target.read) return data
  return {
    ...data,
    unreadCount: Math.max(0, data.unreadCount - 1),
    items: data.items.map((item) => (item === target ? { ...item, read: true } : item)),
  }
}

const withAllRead = (data: Notifications): Notifications => ({
  ...data,
  unreadCount: 0,
  items: data.items.map((item) => (item.read ? item : { ...item, read: true })),
})

/**
 * The top bar's bell: one notification per expired or expiring lot, low-stock product and due follow-up the user may open,
 * unread ones shaded and counted on the badge. Clicking a row marks it read and follows its link; Mark all as read marks the rest.
 */
export function NotificationBell() {
  const { can } = useAuth()
  const allowed = can('products') || can('inquiries')
  const [open, setOpen] = useState(false)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const rootRef = useRef<HTMLDivElement>(null)
  const queryClient = useQueryClient()
  const query = useQuery({
    queryKey: NOTIFICATIONS_KEY,
    queryFn: notificationsApi.get,
    enabled: allowed,
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  })

  // Both writes change the cached list first (a refetch in flight would overwrite it, so it is cancelled), then sync with the
  // server whether the call worked or not.
  const change = async (next: (data: Notifications) => Notifications) => {
    await queryClient.cancelQueries({ queryKey: NOTIFICATIONS_KEY })
    queryClient.setQueryData<Notifications>(NOTIFICATIONS_KEY, (current) => (current ? next(current) : current))
  }
  const sync = () => queryClient.invalidateQueries({ queryKey: NOTIFICATIONS_KEY })
  const markRead = useMutation({
    mutationFn: (key: NotificationKey) => notificationsApi.markRead([key]),
    onMutate: (key) => change((data) => withRead(data, key)),
    onSettled: sync,
  })
  const markAllRead = useMutation({
    mutationFn: () => notificationsApi.markAllRead(),
    onMutate: () => change(withAllRead),
    onSettled: sync,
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
  const { items, unreadCount, totalCount } = data

  function follow(item: NotificationItem) {
    if (!item.read) markRead.mutate({ kind: item.kind, subjectId: item.subjectId })
    setOpen(false)
  }

  return (
    <div className="bell" ref={rootRef}>
      <button
        ref={buttonRef}
        type="button"
        className="bell__button"
        aria-expanded={open}
        aria-controls={PANEL_ID}
        aria-label={unreadCount > 0 ? `Notifications, ${unreadCount} unread` : 'Notifications'}
        title="Notifications"
        onClick={() => setOpen((current) => !current)}
      >
        <BellIcon />
        {unreadCount > 0 && (
          <span className="bell__badge" aria-hidden="true">
            {unreadCount > 99 ? '99+' : unreadCount}
          </span>
        )}
      </button>
      {open && (
        <div id={PANEL_ID} className="bell__panel" role="region" aria-label="Notifications">
          <div className="bell__head">
            <h2 className="bell__title">Notifications</h2>
            <button type="button" className="bell__mark-all" disabled={unreadCount === 0} onClick={() => markAllRead.mutate()}>
              Mark all as read
            </button>
          </div>
          {items.length === 0 ? (
            <div className="bell__empty">
              <EyeOffIcon />
              <p>No new notifications</p>
            </div>
          ) : (
            <ul className="bell__list">
              {items.map((item) => (
                <li key={`${item.kind}:${item.subjectId}`} className={item.read ? 'bell__item' : 'bell__item bell__item--unread'}>
                  <Link to={notificationLink(item)} className="bell__link" onClick={() => follow(item)}>
                    <span className="bell__dot" aria-hidden="true" />
                    <span>
                      {notificationText(item)}
                      {/* Shading is not the only cue: screen readers hear it too. */}
                      {!item.read && <span className="sr-only"> (unread)</span>}
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
          {totalCount > items.length && <p className="muted bell__more">{`Showing the first ${items.length} of ${totalCount}`}</p>}
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 6: Styles**

In `frontend/src/shared/styles/global.css` replace the whole bell block, from the comment `/* The notification bell: a button like Menu, ...` down to and including its `@media (max-width: 639px) { ... }` rule, with:

```css
/* The notification bell: a button like Menu, an unread badge on its corner and a panel below it (a sheet on a phone). The panel
   never grows past the screen: its header stays put and the list scrolls. Unread rows are tinted, bold and dotted. */
.bell { position: relative; }
.bell__button { position: relative; display: inline-flex; align-items: center; justify-content: center; flex: none; min-width: 44px; min-height: 44px; padding: 0; border: 1px solid rgba(255, 255, 255, 0.55); border-radius: 8px; background: rgba(255, 255, 255, 0.12); color: #fff; font: inherit; cursor: pointer; }
.bell__button:hover, .bell__button[aria-expanded='true'] { background: rgba(255, 255, 255, 0.22); }
.bell__button:focus-visible { outline: 3px solid #fff; outline-offset: 2px; }
.bell__badge { position: absolute; top: -0.4rem; right: -0.4rem; box-sizing: border-box; display: inline-flex; align-items: center; justify-content: center; min-width: 1.25rem; height: 1.25rem; padding: 0 0.3rem; border-radius: 999px; background: var(--color-danger); color: #fff; font-size: 0.75rem; font-weight: 700; line-height: 1; }
.bell__panel { position: absolute; top: calc(100% + 0.5rem); right: 0; z-index: 45; box-sizing: border-box; display: flex; flex-direction: column; width: 24rem; max-width: calc(100vw - 1rem); max-height: calc(100vh - var(--admin-topbar-height) - 1rem); overflow: hidden; border: 1px solid var(--color-border); border-radius: var(--radius); background: var(--color-surface); color: var(--color-text); box-shadow: 0 6px 18px rgba(20, 32, 43, 0.1); }
.bell__head { display: flex; flex: none; align-items: center; justify-content: space-between; gap: 0.5rem; padding: 0.25rem 0.5rem 0.25rem 0.75rem; border-bottom: 1px solid var(--color-border); }
.bell__title { margin: 0; font-size: 1rem; }
.bell__mark-all { min-height: 44px; padding: 0 0.5rem; border: 0; border-radius: 8px; background: none; color: var(--color-primary-dark); font: inherit; font-weight: 600; cursor: pointer; }
.bell__mark-all:hover:not(:disabled) { background: #eef2f4; }
.bell__mark-all:disabled { color: var(--color-muted); cursor: default; }
.bell__mark-all:focus-visible, .bell__link:focus-visible { outline: 3px solid var(--color-primary); outline-offset: -3px; }
.bell__list { flex: 1 1 auto; min-height: 0; overflow-y: auto; margin: 0; padding: 0; list-style: none; }
.bell__item + .bell__item { border-top: 1px solid var(--color-border); }
.bell__link { display: flex; align-items: flex-start; gap: 0.5rem; box-sizing: border-box; width: 100%; min-height: 44px; padding: 0.625rem 0.75rem; color: var(--color-text); text-decoration: none; overflow-wrap: anywhere; }
.bell__link:hover { background: #eef2f4; }
.bell__dot { flex: none; width: 0.5rem; height: 0.5rem; margin-top: 0.4em; border-radius: 50%; background: var(--color-primary); visibility: hidden; }
.bell__item--unread { background: #e6f2f0; }
.bell__item--unread .bell__link { font-weight: 600; }
.bell__item--unread .bell__link:hover { background: #d4ebe7; }
.bell__item--unread .bell__dot { visibility: visible; }
.bell__empty { display: flex; flex-direction: column; align-items: center; gap: 0.5rem; padding: 1.5rem 0.75rem; color: var(--color-muted); }
.bell__empty p { margin: 0; }
.bell__more { flex: none; margin: 0; padding: 0.5rem 0.75rem; border-top: 1px solid var(--color-border); font-size: 0.875rem; }
@media (max-width: 639px) {
  .bell { position: static; }
  .bell__panel { position: fixed; top: var(--admin-topbar-height); left: 0.5rem; right: 0.5rem; width: auto; max-width: none; }
}
```

- [ ] **Step 7: System Config refreshes the bell**

`frontend/src/features/settings/SystemConfigPage.tsx`, in the `save` mutation's `onSuccess`, after `queryClient.setQueryData(SETTINGS_KEY, updated)` add:

```tsx
      // A setting can change what the bell shows (the read retention, the expiry window): refresh it now, not within a minute.
      // The key is named, not imported: the settings slice may not import the notifications slice.
      void queryClient.invalidateQueries({ queryKey: ['admin', 'notifications'] })
```

- [ ] **Step 8: Check nothing else used the old shape**

Run: `cd frontend && grep -rn "expiringSoon\|followUpsDue\|all caught up\|alerts'" src --include=*.ts --include=*.tsx`
Expected: no match in `features/notifications`, `shared/test/auth.ts` or `app/layouts` (matches in `features/dashboard` are the dashboard's own `expiringSoon*` fields and stay). Fix any bell-related match the same way as above.

- [ ] **Step 9: Run the tests**

Run: `cd frontend && npx tsc -b && npx eslint src && npx vitest run src/features/notifications src/app/layouts src/features/settings`
then the full suite `npx vitest run` (on an idle machine; every admin page renders the bell through `signedIn`).
Expected: 0 type errors, 0 lint errors, all tests PASS.

- [ ] **Step 10: Commit**

```bash
git add frontend
git commit -m "feat(notifications): unread shading, mark all as read and an empty state in the bell" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Docs and full verification

**Files:**
- Modify: `README.md`, `docs/architecture/backend.md`, `docs/architecture/frontend.md`, `docs/testing/phase1-manual-test-plan.md`

**Interfaces:**
- Consumes: everything above (names, routes, texts and the setting exactly as built; if anything changed during Tasks 1 to 3, the docs follow the code).
- Produces: nothing for later tasks.

- [ ] **Step 1: README**

1. In the System Config settings table, add after the `dashboard_expiry_list_size` row:

```markdown
| `notification_read_retention_hours` | 48 | whole number 1-720 | Hours a notification you have read stays in the bell (plain, not shaded) before it is removed; it then stays removed while the same problem lasts. Changing it also applies to notifications already read |
```

2. Replace the whole paragraph that starts `**The notification bell.** A bell at the right end of the admin top bar`, the four-row group table under it and the paragraph after the table (the one starting `The bell shows only the groups the signed-in user may open`) with:

```markdown
**The notification bell.** A bell at the right end of the admin top bar (on every screen size, next to the Menu button on a phone) lists what needs attention, **one notification per item**, whatever page you are on. Notifications are derived live from batches, stock and inquiries; the only thing stored is, per person, which ones they have read and when.

| Kind | Needs | One per | Text | Link |
|---|---|---|---|---|
| Expired lot | `products` | lot with stock whose expiry date is before today | "{Product}: lot {Lot} expired {n} day(s) ago" | the product page, `/admin/products/{id}` |
| Expiring lot | `products` | lot with stock expiring from today to today + `expiry_alert_days` | "{Product}: lot {Lot} expires in {n} day(s)", or "expires today" | the product page |
| Low stock | `products` | product at or below its reorder level | "{Product}: {q} left (reorder at {r})", or "{Product}: out of stock" | the product page |
| Follow-up | `inquiries` | inquiry due today or overdue (see [Inquiry follow-up](#inquiry-follow-up)) | "Call back {Customer}, due today", or "Call back {Customer}, {n} day(s) overdue" | `/admin/inquiries?followUp=due` |

- **Unread and read.** A notification you have not read is shaded (a tinted row, bold text and a dot; screen readers hear "(unread)"). The badge counts unread notifications only (hidden at 0, "99+" above 99) and the button is named "Notifications, {n} unread". Clicking a row marks it read at once and follows its link. **Mark all as read** in the panel's header (disabled when nothing is unread) marks every unread notification, including any past the first 50. Read state is per person: what you read does not change anyone else's bell.
- **How long a read notification stays.** It stays in the list, plain, for `notification_read_retention_hours` (default 48) after you read it, then it is removed and stays removed while the same problem lasts.
- **A fixed problem disappears at once**, read or not (the lot is written off or sold, the product restocked, the follow-up handled). If it comes back later it is a new, unread notification. A lot that passes its expiry date turns from "expires in" into a new, unread "expired" notification.
- **Order and size.** Unread first, then read; within each, expired lots, expiring lots, low stock, then follow-ups; lots by expiry date, low stock by units on hand (fewest first), follow-ups by date (oldest first). At most 50 are listed, and the panel then says "Showing the first 50 of {n}"; the list scrolls inside the panel. With nothing to show the panel says **No new notifications** under a slashed-eye icon.
- **Who sees it, and when it refreshes.** Only the kinds the signed-in user may open; the bell is hidden for a user who holds neither Products nor Inquiries (an Investor). Escape or a click outside closes the panel and returns focus to the bell; on a phone the panel is a full-width sheet under the top bar. It refreshes every 60 seconds, when the window regains focus, after any change made in the app that can move it and after a System Config save, so a change made elsewhere (another person) can take up to a minute to show. Reading notifications is not recorded in the audit log: it is personal screen state.

The Products page can also open already filtered (for a bookmark or a shared link): `?expiry=expired|soon` and `?lowStock=1` set the **Expiry** select (Any, Expired, Expiring soon) and **Low stock only**, and changing either filter updates the address.
```

3. In the routes table of that section replace the `GET /api/notifications` row with:

```markdown
| `GET /api/notifications` | any signed-in user | `{ items, unreadCount, totalCount }`: at most 50 items, unread first; each is `{ kind, subjectId, read, productId, productName, lotNumber, days, quantity, reorderLevel, customerName }` with `kind` one of `batch-expired`, `batch-soon`, `low-stock`, `follow-up`; `days` is days since expiry, days left, or days overdue (0 = due today); `quantity` is the lot's units or the product's units on hand. Only the kinds the caller's permissions cover; the counts cover every notification. It sits outside `/api/admin` on purpose: the admin routes each need exactly one module permission, and this one mixes two |
| `POST /api/notifications/read` | any signed-in user | `{ items: [{ kind, subjectId }] }` (1 to 100) marks those read for the caller and answers 204. An item that is not live for the caller is ignored, and one already read keeps its first read time. 400 keyed `items` ("Choose at least one notification.", "Mark at most 100 notifications at a time.") or `items[i].kind` ("Unknown notification kind.") |
| `POST /api/notifications/read-all` | any signed-in user | marks every unread notification of the caller read; 204 |
```

4. After the `**Upgrading:** one migration (`AddStockBatches`) ...` paragraph add:

```markdown
**Upgrading (notification read state):** one migration (`AddNotificationReads`) adds the `NotificationReads` table (who read which notification, and when); the setting `notification_read_retention_hours` is created at startup. Nobody has read anything yet, so after the upgrade every notification starts unread.
```

5. In the **Guard tests** paragraph replace `The only exemption is the public inquiry submission (`SubmitInquiry`, `POST /api/inquiries`), which has no signed-in actor; each further exemption needs a written reason.` with `The exemptions are the public inquiry submission (`SubmitInquiry`, `POST /api/inquiries`), which has no signed-in actor, and marking notifications read (`MarkNotificationsRead` and `MarkAllNotificationsRead`, `POST /api/notifications/read` and `/read-all`), which is personal screen state; each further exemption needs a written reason.`

- [ ] **Step 2: Architecture docs**

`docs/architecture/backend.md`:

1. Use-case table row: replace ``| `Notifications/` | `GetNotifications` (the bell's counts, each group limited to the caller's permissions) |`` with ``| `Notifications/` | `GetNotifications` (the bell's list, one item per problem, with the caller's read state), `MarkNotificationsRead`, `MarkAllNotificationsRead` (helper: `NotificationFeed`) |``.
2. In the `ExpiryRules` bullet replace `` `GetNotifications` and `ListBatches` (status per batch) all call it`` with `` `NotificationFeed` (the bell) and `ListBatches` (status per batch) all call it``.
3. Replace the bullet starting `- **Notifications are outside `/api/admin` on purpose.**` with `- **The bell** reads the same definitions through `NotificationFeed`; its read state is described in "Notification read state" below.`
4. Insert this section right before the paragraph that starts `The inquiry follow-up (notes and a call-back date) lives in `Inquiries/``:

```markdown
The bell's read state lives in `Notifications/` and adds one table (`NotificationReads`), through the `AddNotificationReads` migration, and one setting:

- **Notifications stay derived; only reads are stored.** There is no notifications table and no background job. `NotificationFeed` (internal) builds the live list on every request, one item per problem, keyed `(kind, subjectId)`: `batch-expired` and `batch-soon` per batch (`ExpiryRules.FlaggedAsync`, split by comparing the expiry date with today), `low-stock` per product (on hand at or below the reorder level) and `follow-up` per inquiry (`InquiryQueries.DueOn`). `products` covers the first three kinds and `inquiries` the last (`NotificationFeed.KindsFor` asks `IPermissionStore.Has`). The kind names live in `Domain/Notifications/NotificationKinds`.
- **Table.** `NotificationReads` (`NotificationRead`: `UserId` text, `Kind` up to 20 characters, `SubjectId` uuid, `ReadAt` timestamptz), primary key (`UserId`, `Kind`, `SubjectId`). No foreign key to users (identity ids are strings and users are deactivated, not deleted) or to the subject (a batch, a product or an inquiry).
- **Visibility** (`GetNotifications`). No record: unread. A record with `ReadAt` later than now minus `notification_read_retention_hours` (default 48, 1 to 720): read. Older: hidden, with the record kept as the marker, so it stays hidden while the problem lasts; the setting applies when the list is built. Records of the caller's visible kinds whose item is no longer live are deleted in the same request (best effort: a concurrent delete of the same rows, a `DbUpdateConcurrencyException`, is ignored), so a fixed problem vanishes and a recurrence is unread. A batch that passes its expiry date changes kind, so it is a new item. Order: unread first, then kind, then expiry date, units on hand then name, follow-up date; at most 50 items (`GetNotifications.MaxItems`), with `UnreadCount` and `TotalCount` over all of them. The server sends numbers and names (`days`, `quantity`, `reorderLevel`, `lotNumber`, `customerName`); the front end writes the sentences.
- **Marking read.** `MarkNotificationsRead` (`POST /api/notifications/read`, 1 to 100 items; 400 on an empty or oversized list or an unknown kind) and `MarkAllNotificationsRead` (`POST /api/notifications/read-all`, every unread item, past the first 50 too) insert records for the signed-in user (`CurrentUser.Id`), only for items live and permitted for them now, and never touch an existing record, so reading again does not extend the retention. A racing insert of the same key (two tabs) is a unique violation (`DbErrors.IsUniqueViolation`): the save is retried one row at a time and the clashing row counts as already read.
- **Not audited.** Which notifications a person has read is personal screen state, not a business change: both use cases are on the `AuditGuardTests` exemption list and both routes are in `AuditWriteRouteGuardTests` with that reason. `GetNotifications` deletes cleared records but keeps its read (`Get...`) name: it removes nothing a person did.
- **Outside `/api/admin` on purpose.** Every `/api/admin` route group requires exactly one module permission (`RequirePermission`), and the bell mixes `products` and `inquiries`, so the three routes need only a sign-in and each use case filters by the caller's roles.
```

5. In the Guards bullet replace `(today only `SubmitInquiry`, the anonymous public submission)` with `(today `SubmitInquiry`, the anonymous public submission, and `MarkNotificationsRead` and `MarkAllNotificationsRead`, personal screen state)`.
6. In the Api `Endpoints/` bullet replace `` `NotificationEndpoints` maps `GET /api/notifications`, which is outside `/api/admin` and needs only a signed-in user (see "Batches and expiry" above)`` with `` `NotificationEndpoints` maps `GET /api/notifications`, `POST /api/notifications/read` and `POST /api/notifications/read-all`, which are outside `/api/admin` and need only a signed-in user (see "Notification read state" above)``.

`docs/architecture/frontend.md`:

1. Replace the whole paragraph starting `**The notification bell** is its own slice` with:

```markdown
**The notification bell** is its own slice, `notifications`, exported through `index.ts` as `NotificationBell` and rendered by `AdminLayout` (the `app` layer) in the top bar, next to the Menu button. `SLICES` lists it as `notifications: ['auth']`: it reads `useAuth().can` to show the bell only to a user who holds `products` or `inquiries`. It asks `GET /api/notifications` (`['admin', 'notifications']`, refetched every 60 seconds and when the window regains focus) and gets `{ items, unreadCount, totalCount }`; the badge is `unreadCount` (capped at "99+"; the button's accessible name "Notifications, {n} unread" carries the real number). Each item is one row: `format.ts` writes the sentence from the server's numbers (`notificationText`) and picks the link (`notificationLink`: the product page `/admin/products/{productId}`, or `/admin/inquiries?followUp=due` for a follow-up), so the slice still needs no edge to `products` or `inquiries`. Unread rows carry `bell__item--unread` (tint, bold text, dot) and a visually hidden "(unread)". Clicking a row and **Mark all as read** are mutations that first cancel the query and write the expected answer into the cache (`withRead`, `withAllRead`), so the row and the badge change before the server answers, and invalidate the key when the call settles, success or not. An empty list shows a slashed-eye icon and "No new notifications"; when `totalCount` is above the number of items the panel says "Showing the first {n} of {total}". The panel is a flex column whose list scrolls, so it never grows past the screen. Every mutation that changes stock, products, sales, inquiries, notes, follow-ups or batches invalidates `['admin']`, which covers the bell's key, and the System Config save invalidates `['admin', 'notifications']` by name (the `settings` slice may not import `notifications`), so a changed retention or expiry window shows at once.
```

2. In the `**The bell's freshness.**` bullet replace `refreshes it; a change made elsewhere` with `refreshes it, and so does a System Config save; a change made elsewhere`.

- [ ] **Step 3: Manual test plan**

In `docs/testing/phase1-manual-test-plan.md`:

1. Line 3 (the intro sentence): replace `batches with expiry alerts and the notification bell.` with `batches with expiry alerts and the notification bell, and the bell's read state.`
2. In the scenario table add after the `S15` row:

```markdown
| S16 | Staff and Owner, then SuperAdmin and Investor | Read notifications one by one and all at once and watch the shading and the badge follow, compare two people's bells, fix a problem and watch it go (and come back unread when it recurs), shorten the read retention in System Config and see read notifications leave and stay gone, watch a lot turn from expiring to expired, and see the empty bell | EX15–EX24 |
```

3. `G1`: replace `lists the eight built-ins (admin_products_page_size 20, dashboard_low_stock_list_size 10, inquiry_max_per_minute_per_visitor 10, inquiry_max_quantity_per_line 999, product_max_retail_price 10000000, report_range_days 7,30,90, shop_page_size 12, stock_history_rows 200)` with `lists the eleven built-ins (admin_products_page_size 20, dashboard_expiry_list_size 10, dashboard_low_stock_list_size 10, expiry_alert_days 90, inquiry_max_per_minute_per_visitor 10, inquiry_max_quantity_per_line 999, notification_read_retention_hours 48, product_max_retail_price 10000000, report_range_days 7,30,90, shop_page_size 12, stock_history_rows 200)`.
4. `EX10`: replace `The bell follows `expiry_alert_days` too (its text says "expiring within 25 days") but can take up to 60 seconds, or a refocus of the window, to catch up.` with `The bell follows `expiry_alert_days` too, straight after the save for the SuperAdmin's own bell (another signed-in user's within 60 seconds or on a refocus of the window): with 25 days its only "expires in" row is "Amoxicillin 500mg Capsule: lot AMX-0907 expires in 20 days".`
5. Replace the whole `EX11` row with:

```markdown
| EX11 | **Bell badge, rows and links.** Make two more things happen: Adhesive Bandages → **Edit** `BND-1` → Expiry date **yesterday** (allowed for an existing lot) → **Save** (a red **Expired** badge appears); Inquiries → any open inquiry (for example **Maria Santos**) → **Set follow-up** with today's date → **Save**. Look at the bell at the right end of the top bar on any page. Click it; click each row in turn (reopening the bell each time) | The badge shows the number of unread rows and the button is named "Notifications, {n} unread" (it reports expanded when open). There is **one row per lot, product or inquiry**: "Adhesive Bandages (100 pcs): lot BND-1 expired 1 day ago" with the other expired lots first, then each expiring lot ("{Product}: lot {Lot} expires in {n} days", soonest first, matching the Dashboard's Expiring soon list), then each low-stock product, fewest units first ("{Product}: {n} left (reorder at {r})" or "{Product}: out of stock"), then "Call back Maria Santos, due today". Unread rows are shaded. A lot or low-stock row opens that product's page (`/admin/products/{id}`); the follow-up row opens **Inquiries** on the pressed **Follow-up due** chip (`?followUp=due`); each click closes the panel and lowers the badge by one. **Escape** closes the panel and returns focus to the bell; a click elsewhere on the page closes it too. On untouched demo data (a fresh database) the bell shows 8: "Paracetamol 500mg Tablet: lot PCM-2301 expired 20 days ago", "Amoxicillin 500mg Capsule: lot AMX-0907 expires in 20 days", "Paracetamol 500mg Tablet: lot PCM-2402 expires in 45 days", "Ibuprofen 200mg Tablet: lot IBU-1108 expires in 60 days" and four low-stock products. (Read state and Mark all as read: section 2.8f) | |
```

6. Replace the whole `EX12` row with:

```markdown
| EX12 | **Who sees the bell.** (a) Sign in as **Investor** (Dashboard and Reports, no Products or Inquiries): the top bar has **no bell**. Open the Dashboard: the **Expired** and **Expiring soon** cards and the list are there, the product names are plain text and the expired row has **no Write off**. In dev tools send `GET /api/notifications` (same `Authorization` header as the app). (b) As SuperAdmin → **Roles** → tick **Inquiries** on Investor and **Save**; reload as Investor. (c) Untick it again. (d) As **Staff** open any page | (a) As described: the API call is allowed for any signed-in user and answers `{ "items": [], "unreadCount": 0, "totalCount": 0 }`; the cards use the Dashboard permission, not the bell. (b) The bell appears with **only** follow-up rows ("Call back Maria Santos, due today", from EX11); with none due there is no badge and the panel shows a slashed-eye icon and "No new notifications". Lot and low-stock rows never appear, and `GET /api/notifications` lists only `follow-up` items. (c) The bell disappears again after the permission change reaches the browser (reload). (d) Staff (Products and Inquiries) sees all four kinds, but no Dashboard | |
```

7. `EX13`: replace `every row at least 44 px tall and its text wraps instead of running off the screen.` with `with the **Notifications** title and **Mark all as read** at the top, every row at least 44 px tall and its text wraps instead of running off the screen; with more rows than fit, the list scrolls inside the sheet while the header stays put.`
8. Insert this section right after the `EX14` row (before `### 2.9 Investor (read-only) — S6`):

```markdown

### 2.8f Notification read state (Staff, Owner, SuperAdmin, Investor) — S16

The bell has one notification per expired or expiring lot, low-stock product and due follow-up. A notification you have not read is **shaded** (tinted row, bold text, a dot); the badge counts only those. Clicking a row or **Mark all as read** marks notifications read **for you only**. A read notification stays, plain, for `notification_read_retention_hours` (default **48**) after you read it, then it is removed and stays removed while the same problem lasts; a problem that is fixed disappears at once, read or not, and if it happens again it is a new, unread notification. Reading is not audited. (The "Showing the first 50 of N" note needs more than 50 notifications and is covered by the automated tests.)

**Setup.** A fresh database with the demo data, signed in as **Staff** in one browser profile and as **Owner** in a second one (so the two bells can be compared). Run EX15 to EX24 in order.

| ID | Steps | Expect | Result |
|---|---|---|---|
| EX15 | **Unread shading and the badge.** As Staff open the bell | The badge shows **8** and the button is named "Notifications, 8 unread". Every row has a tinted background, bold text and a dot on its left. The header reads **Notifications** with a **Mark all as read** button that is enabled. The rows are in the order of EX11 (expired lot, then expiring lots by date, then low stock by units on hand) | |
| EX16 | **Read one by clicking.** Click "Amoxicillin 500mg Capsule: lot AMX-0907 expires in 20 days". Reopen the bell. Reload the page and reopen it. Click the same row again | The badge drops to **7** the moment you click (before the page changes), the panel closes and the Amoxicillin product page opens. Reopened, that row is plain (no tint, normal weight, no dot) and listed after every unread row; the other rows are still shaded. After the reload it is still read (the server keeps it). Clicking the read row again opens the product and leaves the badge at 7 | |
| EX17 | **Per person.** In the Owner profile open the bell. Click a low-stock row there. Back in the Staff profile, reload | The Owner's bell still shows the Amoxicillin row **unread** and a badge of 8 (Staff's reading did not touch it). After the Owner reads the low-stock row, Staff's bell still shows that row unread | |
| EX18 | **Mark all as read.** As Staff open the bell and click **Mark all as read**. Reload and reopen. As Owner open the **Audit log** | At once every row turns plain, the badge disappears, the button is named "Notifications", **Mark all as read** is disabled and the panel stays open. After the reload the rows are still listed, all read (they stay for 48 hours). The Audit log has no entry for reading or marking notifications | |
| EX19 | **A fixed problem disappears; a recurrence is new.** As Staff pick one low-stock row (an untracked product is simplest; a tracked one also needs a Lot number and Expiry date to receive and a Batch for Damaged) and note its numbers. Open the product and record **Received** with enough units to go above its reorder level. Open the bell. Then record **Damaged** (or an **Adjustment**) taking the stock back to its reorder level or below, and open the bell again. Finally, as Owner, **Write off** `PCM-2301` on the Dashboard and look at both bells | After receiving, the product's row is gone from the bell (it was read: read rows go too). After the stock drops again the row is back, **shaded and counted on the badge**, though it was read before. After the write-off the "PCM-2301 expired" row is gone from the Owner's bell at once and from Staff's on its next refresh (within 60 seconds or on a refocus of the window) | |
| EX20 | **The retention setting.** Sign in as SuperAdmin → **System Config**. Find `notification_read_retention_hours`. Enter `0`, `721`, `abc` and `1.5`, saving each time. Then enter `1` and **Save** while watching the bell | The row shows value **48** and the remark "How many hours a notification you have read stays in the bell before it is removed." Each bad value is refused with "Enter a whole number from 1 to 720." under the input. `1` saves ("Saved 1 setting.") and the SuperAdmin's bell refreshes straight away (no 60-second wait) | |
| EX21 | **A read notification leaves after the retention and stays gone.** With the setting at `1` (EX20), make Staff's reads older than an hour: wait an hour after EX18, or run `psql -U postgres -h localhost -d medical_depot -c "UPDATE \"NotificationReads\" SET \"ReadAt\" = now() - interval '2 hours'"`. As Staff reload and open the bell; click **Mark all as read** if it is enabled; reload again. Then as SuperAdmin set the setting back to `48` and **Save**; as Staff reload | Every notification read more than an hour ago is gone; the ones that are still unread (for example a row that recurred in EX19 after you read it) remain. With nothing left the panel shows the slashed-eye icon and **No new notifications**, and the badge is hidden. Reloading or Mark all does not bring the removed rows back while their problems last. Back at `48`, rows read two hours ago are listed again as read (the setting applies to notifications already read, as long as their records were kept) | |
| EX22 | **An expiring lot that expires is a new notification.** As Staff, with the "Ibuprofen 200mg Tablet: lot IBU-1108 expires in 60 days" row read: Products → **Ibuprofen 200mg Tablet** → **Edit** `IBU-1108` → Expiry date **yesterday** → **Save**. Open the bell | The "expires in" row is gone and a new, **shaded** row "Ibuprofen 200mg Tablet: lot IBU-1108 expired 1 day ago" appears among the expired lots; the badge goes up by one | |
| EX23 | **The empty bell.** As SuperAdmin → **Roles**, tick **Inquiries** on Investor and **Save**; make sure no follow-up is due (clear Maria Santos's follow-up from EX11). Sign in as Investor and open the bell. Untick Inquiries again afterwards | No badge; the button is named "Notifications". The panel has the **Notifications** header with **Mark all as read** disabled, a slashed-eye icon and the text **No new notifications**, and no rows | |
| EX24 | **Keyboard and phone.** At 375 × 812 (then 320 wide) as Staff: Tab to the bell and press Enter, Tab through **Mark all as read** (when enabled) and the rows, press Enter on an unread row. Reopen and press **Escape** | Every control shows a focus outline; a disabled Mark all as read is skipped. Enter on a row marks it read and follows it, like a click. The panel is a full-width sheet under the top bar, the header stays at the top while the list scrolls, every row is at least 44 px tall, and the page never scrolls sideways. **Escape** closes the sheet and focus returns to the bell | |
```

9. In "3. Known limits", replace `the bell is a live summary with no read state, dismissing or history.` with `the bell keeps a read state per person, but there is no dismiss button, no "mark as unread", no notification time ("2 hours ago") and no history beyond the read retention hours.`
10. In the sign-off table add after the `Batches, expiry alerts and the bell (EX)` row:

```markdown
| Notification read state (EX15–EX24) | | | |
```

- [ ] **Step 4: Full verification**

1. Stop the dev API server. `cd backend && dotnet build -v q 2>&1 | tail -3`. Expected: Build succeeded, 0 errors.
2. `dotnet test tests/MedicalDepot.Application.Tests --no-build -- xUnit.ParallelizeTestCollections=false` and `dotnet test tests/MedicalDepot.Architecture.Tests --no-build -- xUnit.ParallelizeTestCollections=false`. Expected: all pass.
3. `dotnet test tests/MedicalDepot.Api.Tests --no-build -- xUnit.ParallelizeTestCollections=false` (about **11 minutes**; run it in the background and wait for it). Expected: all pass. If a test fails with a database connection error, rerun that class alone (`--filter "FullyQualifiedName~<Class>"`) before investigating.
4. `cd frontend && npx tsc -b && npx eslint src && npx vitest run` on an idle machine. Expected: 0 type errors, 0 lint errors, all tests pass.
5. Restart the dev API and the front end, and check in the browser on a fresh demo database: the bell's shading, a row click (badge drops at once), **Mark all as read**, the empty state (EX23), a System Config save of `notification_read_retention_hours` refreshing the bell, and the bell at 375 px and 320 px with no sideways scrolling.

Report any failure with its output; do not mark this step done on a partial run.

- [ ] **Step 5: Commit**

```bash
git add README.md docs/architecture docs/testing
git commit -m "docs: notification read state" -m "Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

Then stop: do not merge or push. Report the branch name, the commits, the test results (with counts) and anything not verified.
