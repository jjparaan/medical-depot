# Daily Sales Report Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax.

**Goal:** A Daily sales tab on Reports: a row per day, a day's detail, CSV export and Print / Save as PDF.

**Architecture:** Two read-only queries in `Application/Reports` computed from `Sales` and their lines; two endpoints; components in `features/reports`. No migration, no new package.

**Tech Stack:** ASP.NET Core .NET 10, EF Core + PostgreSQL, React 19 + TypeScript, TanStack Query, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-25-daily-sales-report-design.md`. Read it with the task.

## Global Constraints

- Tab label `Daily sales`, address `?report=sales`, parameters `from`, `to`, `day` (all `yyyy-MM-dd`).
- Both endpoints need the `reports` **and** `sales` permissions; without `sales` there is no tab.
- Days are Philippine calendar days of `SoldAt` (use `PhilippineTime`). Voided sales are left out of every total.
- Revenue = `quantity x unitPrice - vatRemoved - discount`; cost = `quantity x unitCost`; profit = revenue - cost.
- Range: at most 92 days inclusive, `from` <= `to`, `to` <= today. Default: the last 7 days ending today.
- The claimant's name and ID number never appear in these responses, screens or files.
- No new NuGet or npm package.
- Branch `feature/daily-sales-report`; one commit per task, trailer `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. Never push or merge.
- TDD: write the failing test, see it fail, implement, see it pass.

---

### Task 1: The API

**Files:**
- Create: `backend/src/MedicalDepot.Application/Reports/SalesReportDtos.cs`, `GetDailySales.cs`, `GetSalesDay.cs`
- Modify: `backend/src/MedicalDepot.Application/DependencyInjection.cs` (register both next to `GetTopInquired`), `backend/src/MedicalDepot.Api/Endpoints/ReportEndpoints.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/ReportsSalesTests.cs` (helpers in `ReportsSupport.cs`; see `SalesSummaryTests.cs` for how to write sales directly)

**Produces:** `GET /api/admin/reports/sales?from&to` -> `DailySalesDto`; `GET /api/admin/reports/sales/{day}` -> `SalesDayDto`.

- [ ] **Step 1: Write the DTOs**

```csharp
namespace MedicalDepot.Application.Reports;

public record SalesTotals(int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit);
public record DailySalesRow(DateOnly Date, int SalesCount, decimal Revenue, decimal VatRemoved, decimal Discount, decimal Cost, decimal Profit);
/// <param name="Days">Every day of the range, newest first.</param>
public record DailySalesDto(DateOnly From, DateOnly To, List<DailySalesRow> Days, SalesTotals Total);
public record DaySaleRow(Guid Id, DateTimeOffset SoldAt, string? CustomerName, string Source, string? DiscountType, bool Voided, decimal Total, string SoldBy);
public record DayItemRow(Guid ProductId, string Name, int Quantity, decimal Revenue, decimal Cost, decimal Profit);
public record DayDiscountRow(string Type, int SalesCount, decimal VatRemoved, decimal Discount);
public record SalesDayDto(DateOnly Date, SalesTotals Total, List<DaySaleRow> Sales, List<DayItemRow> Items, List<DayDiscountRow> Discounts);
```

- [ ] **Step 2: Write the failing API tests** in `ReportsSalesTests.cs`, with a `MutableClock` as in `SalesSummaryTests`, clearing sales first. One test per bullet, asserting exact figures:
  - A sale at 15:59:59 UTC on D and one at 16:00:00 UTC on D land on Philippine days D and D+1.
  - `from`..`to` of 3 days with sales on one gives 3 rows, newest first, zeros on the others, and a total equal to the sum.
  - A voided sale is in no total, item or discount figure, and is in the day's `sales` with `voided: true`.
  - A line with quantity 1, price 112, VAT removed 12, discount 20, cost 50 gives revenue 80, profit 30; the day's discounts list is `Senior` then `Pwd`, both always present, with counts and sums.
  - Revenue, cost and count for today equal `GET /api/admin/sales/summary?period=today`.
  - Items group by product, highest revenue first, taking the name from that product's latest sale of the day.
  - `customerName` of a sale from an inquiry is the inquiry's name.
  - 400 with the field key for: missing `from`, bad `to`, `from` after `to`, `to` tomorrow, 93 days (92 is 200), `day` = `2026-13-01`, `day` tomorrow.
  - 401 anonymous; 403 for a role holding only `reports` (Investor) and for one holding only `sales` (see `ReportsAccessTests.cs` / `RoleManagementTests.cs` for making such a role); 200 for Owner.
  - The day response text contains neither the claimant name nor the ID number of a discounted sale.

- [ ] **Step 3: Run** `dotnet test tests/MedicalDepot.Api.Tests --filter ReportsSalesTests` from `backend/`. Expected: FAIL (404s).

- [ ] **Step 4: Implement**

`GetDailySales.cs`:

```csharp
using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

/// <summary>Sales per Philippine day over a range. Voided sales are left out; nothing is stored.</summary>
public sealed class GetDailySales(IAppDbContext db, TimeProvider clock)
{
    public const int MaxDays = 92;

    public async Task<Result<DailySalesDto>> ExecuteAsync(string? fromText, string? toText)
    {
        var today = PhilippineTime.DateOf(clock.GetUtcNow());
        var errors = new ValidationErrors();
        var from = SalesDays.Parse(fromText);
        var to = SalesDays.Parse(toText);
        if (from is null) errors.Add("from", SalesDays.BadDateMessage);
        if (to is null) errors.Add("to", SalesDays.BadDateMessage);
        else if (to > today) errors.Add("to", "To cannot be after today.");
        if (from > to) errors.Add("from", "From cannot be after To.");
        else if (from is { } f && to is { } t && t.DayNumber - f.DayNumber >= MaxDays)
            errors.Add("from", $"Choose {MaxDays} days or fewer.");
        if (errors.HasErrors) return errors;

        var (start, end) = (SalesDays.StartOf(from!.Value), SalesDays.StartOf(to!.Value.AddDays(1)));
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.Status == SaleStatus.Completed && s.SoldAt >= start && s.SoldAt < end)
            .ToListAsync();
        var byDay = sales.ToLookup(s => PhilippineTime.DateOf(s.SoldAt));

        var days = new List<DailySalesRow>();
        for (var day = to.Value; day >= from.Value; day = day.AddDays(-1))
        {
            var t = SalesDays.Totals(byDay[day].ToList());
            days.Add(new DailySalesRow(day, t.SalesCount, t.Revenue, t.VatRemoved, t.Discount, t.Cost, t.Profit));
        }

        return new DailySalesDto(from.Value, to.Value, days, SalesDays.Totals(sales));
    }
}

/// <summary>What both sales reports share: reading a date, where a Philippine day starts, and the totals of some sales.</summary>
internal static class SalesDays
{
    public const string BadDateMessage = "Enter a date as yyyy-MM-dd.";

    public static DateOnly? Parse(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>Philippine midnight as a UTC instant (Npgsql only writes UTC).</summary>
    public static DateTimeOffset StartOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), PhilippineTime.Offset).ToUniversalTime();

    /// <summary>Totals of completed sales; the caller leaves voided ones out.</summary>
    public static SalesTotals Totals(IReadOnlyCollection<Sale> sales)
    {
        var lines = sales.SelectMany(s => s.Lines).ToList();
        var revenue = lines.Sum(l => l.Net);
        var cost = lines.Sum(l => l.Quantity * l.UnitCost);
        return new SalesTotals(sales.Count, revenue, lines.Sum(l => l.VatRemoved), lines.Sum(l => l.DiscountAmount), cost, revenue - cost);
    }
}
```

If `ValidationErrors` has no `HasErrors`, or `Result<T>` does not convert from it that way, use what `GetSalesSummary` and `RecordWalkInSale` use.

`GetSalesDay.cs`: parse `day` with `SalesDays.Parse`; 400 on `day` when bad or after today. Load every sale of `[StartOf(day), StartOf(day + 1))` with lines, ordered by `SoldAt` then `Id`. `completed` = not voided.
  - `Total` = `SalesDays.Totals(completed)`.
  - `Sales`: all of them; `Total` = sum of `Net`; `Source` and `DiscountType` as `ToString()`; `CustomerName` = the inquiry's name when `InquiryId` is set (load those inquiries' names in one query), else `Sale.CustomerName`.
  - `Items`: completed lines grouped by `ProductId`; `Name` from the last sold line; ordered by revenue descending then name.
  - `Discounts`: for `DiscountType.Senior` then `DiscountType.Pwd`: count of completed sales of that type, sum of their lines' `VatRemoved` and `DiscountAmount`.

`ReportEndpoints.cs`, inside `MapReports`:

```csharp
group.MapGet("/sales", DailySales).RequirePermission(Permissions.Sales);
group.MapGet("/sales/{day}", SalesDay).RequirePermission(Permissions.Sales);
```
```csharp
private static async Task<IResult> DailySales(GetDailySales getDailySales, string? from, string? to) =>
    (await getDailySales.ExecuteAsync(from, to)).ToOk();

private static async Task<IResult> SalesDay(string day, GetSalesDay getSalesDay) =>
    (await getSalesDay.ExecuteAsync(day)).ToOk();
```

- [ ] **Step 5: Run** `dotnet test` from `backend/` (all projects; stop the running API first only if the build says its files are locked, and report that). Expected: PASS.
- [ ] **Step 6: Commit** `feat(api): daily sales report`.

---

### Task 2: The screens and CSV

**Files:**
- Create in `frontend/src/features/reports/`: `DailySalesReport.tsx` (chooses range or day view from the address), `DailySalesRange.tsx`, `DailySalesDay.tsx`, `salesCsv.ts`, `DailySalesReport.test.tsx`
- Modify: `ReportsPage.tsx`, `ReportsPage.test.tsx`, `api.ts`, `types.ts`, `reportsFixtures.ts`, `frontend/eslint.config.js` (`reports: ['auth', 'sales']`), `frontend/src/features/sales/index.ts` (export `sourceLabels`, `discountLabels`, `customerLabel`, `PrintSlipButton` not needed)

**Consumes:** Task 1's two endpoints (JSON in camelCase, `date`/`from`/`to` as `yyyy-MM-dd`).

- [ ] **Step 1: Types and calls.** In `types.ts`, mirror Task 1's records as `SalesTotals`, `DailySalesRow`, `DailySales`, `DaySaleRow` (`source: 'Inquiry'|'WalkIn'|'Phone'|'Chat'|'Other'`, `discountType: 'Senior'|'Pwd'|null`), `DayItemRow`, `DayDiscountRow`, `SalesDay`. In `api.ts`:

```ts
dailySales: (from: string, to: string) => api<DailySales>('/admin/reports/sales', { query: { from, to } }),
salesDay: (day: string) => api<SalesDay>(`/admin/reports/sales/${day}`),
```
Add `ROUTES.dailySales`, fixtures `dailySales()` and `salesDay()` to `reportsFixtures.ts`.

- [ ] **Step 2: Failing tests** (`renderApp('/admin/reports?report=sales')`, `signedIn('Owner')`):
  - Owner sees a fifth tab `Daily sales`; `signedIn('Investor')` sees four, and `?report=sales` shows Top products and calls no sales route.
  - On the tab: no Period buttons; the intro reads `What was sold, by day in Philippine time. Voided sales are left out of totals.` (the demand sentence is shown on the other four tabs only).
  - First load asks for `from` = today minus 6 and `to` = today (`todayInManila`, `daysFromTodayInManila`).
  - `?from=2026-01-01&to=2026-06-01` shows `Choose 92 days or fewer.` and calls nothing; From after To shows `From cannot be after To.`
  - The table has a row per day and a total row; a date links to `?report=sales&day=<date>` (keeping from and to).
  - `?day=` shows the four sections `Totals`, `Sales`, `Items sold`, `Discounts and VAT`; a voided sale carries a `Voided` badge; the time links to `/admin/sales/{id}` for a user with `record_sales`; `Back to all days` returns to the same range.
  - Each Export button calls `downloadCsv` (mocked as in the other report tests) with the file name and rows below.
  - A failed load shows `Could not load this report.` with Retry; a day with no sales shows `No sales on this day.`

- [ ] **Step 3: Run** `npx vitest run src/features/reports` from `frontend/`. Expected: FAIL.

- [ ] **Step 4: Implement.**
  - `ReportsPage.tsx`: add `{ key: 'sales', label: 'Daily sales' }`, filtered out unless `useAuth().can('sales')` (an unavailable or unknown name falls back to `top`); hide `RangeSelector` on `open` and `sales`; swap the intro as tested.
  - Address: read `from`, `to`, `day` with `useSearchParams`; date changes use `setParams(..., { replace: true })` and keep `report=sales`; day links are pushed.
  - Range view: two `DatePicker`s in a `FilterBar`, labelled `From` and `To` (follow `features/audit/AuditFilters.tsx`), `max` = today; `useQuery(['admin','reports','sales', from, to])` with `enabled` only when the dates are valid. Put each section in the existing `ReportSection` card where its props fit (heading `Daily sales`, Export CSV in the header); copy the table pattern of `TopInquiredReport.tsx`: `report-table`, explicit roles, `data-label` on cells, `SortableHeader` plus `SortSelect` (phone only) with `sortRows`. Columns: Date, Sales, Revenue, VAT removed, Discount, Cost, Profit; default sort Date descending. The total row is a `<tfoot>` that does not sort. Money with `formatMoney`; the date with `formatExpiryDate` (it carries the year).
  - Day view: heading with the date; `Back to all days`; totals as the `card` stats used in `features/sales/SalesSummary.tsx`; Sales table (Time, Customer, Source, Discount, Total, Sold by; default time ascending); Items table (Product, Quantity, Revenue, Cost, Profit; default revenue descending); Discounts table (Discount, Sales, VAT removed, Discount given). Labels from `@/features/sales`.
  - `salesCsv.ts`: pure functions returning `CsvCell[][]`, money as numbers:
    - `dailyRows(report)`: `['Date','Sales','Revenue','VAT removed','Discount','Cost','Profit']`, a row per day as returned, then `['Total', ...]`. File `daily-sales-<from>-to-<to>.csv`.
    - `saleRows(day)`: `['Time','Customer','Source','Discount','Status','Total','Sold by']`; time via `formatDateTime`; Status `Completed` or `Voided`. File `sales-<day>.csv`.
    - `itemRows(day)`: `['Product','Quantity','Revenue','Cost','Profit']`. File `items-<day>.csv`.

- [ ] **Step 5: Run** `npx vitest run --maxWorkers=3`, `npx tsc -b`, `npm run lint`, `npm run build`. Expected: all pass (3 older lint warnings).
- [ ] **Step 6: Commit** `feat(admin): daily sales report with CSV export`.

---

### Task 3: Print / Save as PDF, and docs

**Files:**
- Modify: `DailySalesReport.tsx`, `DailySalesRange.tsx`, `DailySalesDay.tsx`, `DailySalesReport.test.tsx`, `frontend/src/shared/styles/global.css`, `docs/architecture/frontend.md`, `docs/architecture/backend.md` (if it lists report queries), `docs/testing/phase1-manual-test-plan.md`

- [ ] **Step 1: Failing test:** both views have a `Print / Save as PDF` button that calls `window.print` (stubbed) once; a print header holds the store name from `GET /api/admin/sales/store-info` (the `storeInfoQuery` of `features/sales`, exported through its `index.ts`; omitted when empty or failed), the title `Daily sales`, the dates (or day) and `Printed <date and time>`.
- [ ] **Step 2: Run it, see it fail.**
- [ ] **Step 3: Implement.** Wrap each view in `<div className="daily-report">`; the header is `<div className="print-only">`. CSS rules:
  - `.print-only { display: none; }` on screen, shown in print.
  - In `@media print`, scoped with `:has(.daily-report)`: white background; hide the admin top bar, side menu, page intro, `.tabs`, `.filter-bar`, buttons and the sort dropdown (read `AdminLayout` for the class names); no card borders or shadows; dates and times keep their text but not link styling.
  - Tables must print as tables: find the media queries that turn `.report-table` into cards and make them `screen and (...)`, so paper is never treated as a phone. `thead` repeats, rows do not split (`break-inside: avoid`).
  - The existing slip rules (`body:has(> .slip)`) must still print the slip alone.
- [ ] **Step 4: Docs.** `frontend.md`: the new files under `reports/`, the edge `reports` -> `auth`, `sales` in the slice table and the "No cycles" list. Manual test plan: add rows after RP11 for the tab and who sees it, the range rules, a day's four sections and a voided sale, the three CSV files, Print / Save as PDF of both views, and that the sales slip still prints alone. Say in RP1 that Owner also sees Daily sales.
- [ ] **Step 5: Run** `npx vitest run --maxWorkers=3`, `npx tsc -b`, `npm run lint`, `npm run build`.
- [ ] **Step 6: Commit** `feat(admin): print or save the daily sales report as PDF`.
