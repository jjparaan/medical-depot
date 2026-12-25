# Payment Methods and Cash Count Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Record how each sale was paid, and compare the counted cash with what the app expects at the end of the day.

**Architecture:** Two nullable columns on `Sales`, a new `CashCounts` table with one row per Philippine day, use cases in `Application/Sales`, additions to the two sales reports. Front end in `features/sales` and `features/reports`.

**Tech Stack:** ASP.NET Core .NET 10, EF Core + PostgreSQL, React 19 + TypeScript, TanStack Query, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-25-payments-cash-count-design.md`. Read it with the task; it wins over this plan.

## Global Constraints

- Methods, in this order everywhere: `Cash`, `GCash`, `Maya`, `Card`, `BankTransfer` ("Bank transfer"), `Other`. Null = "Not recorded".
- A new sale without a method is a 400 on `paymentMethod`: "Choose how it was paid." Nothing is preselected on screen.
- Reference number: optional, at most 60 characters, trimmed, dropped for Cash.
- Cash received and change are screen helpers only: never sent, never saved, never block recording.
- Days are Philippine calendar days (`PhilippineTime`, `SalesDays.StartOf`). `todayInManila()` on the front end.
- `cash sales` = cash sales made that day, voided ones included. `refunds` = cash sales voided that day, whenever made. `expected = starting cash + cash sales - refunds - cash taken out`. `difference = counted - expected`.
- The expected amount never leaves the API, and never shows, before that day's count is saved.
- Report totals leave out voided sales, so payments add up to Revenue.
- Permissions: counting needs `record_sales`; earlier counts need `record_sales` and `sales`; changing a payment needs `sales`.
- Every write use case takes `IAuditLog` (area `AuditAreas.Sales`). Write routes are listed in `AuditWriteRouteGuardTests`.
- No new NuGet or npm package. No new edge in `SLICES` (`frontend/eslint.config.js`).
- Follow the existing UI: `Modal`, `Field`, `FilterBar`, `report-table` with roles, `SortableHeader` + phone-only `SortSelect`, `Pagination`, `notify`. Everything works at 375 px wide.
- Branch `feature/payments-cash-count`; one commit per task, trailer `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`. Never push or merge.
- TDD: failing test first. **This machine is slow:** run only the test classes or files you touch, one test command at a time. API tests: `dotnet build` once, then `dotnet test <project> --no-build --filter "FullyQualifiedName~X" -- xUnit.MaxParallelThreads=2`. Front end, from `frontend/`: `npx vitest run <files> --maxWorkers=3`.

---

### Task 1: Payment on a sale (API)

**Files:**
- Create: `backend/src/MedicalDepot.Domain/Sales/PaymentMethod.cs`, `backend/src/MedicalDepot.Application/Sales/SalePayment.cs`, `backend/src/MedicalDepot.Application/Sales/ChangeSalePayment.cs`, migration `AddSalePayment`
- Modify: `Domain/Sales/Sale.cs`, `Application/Sales/{RecordSale,RecordWalkInSale,SaleDto,ListSales}.cs`, `Application/DependencyInjection.cs`, `Infrastructure/Persistence/AppDbContext.cs`, `Api/Endpoints/SalesEndpoints.cs`
- Test: create `backend/tests/MedicalDepot.Api.Tests/SalePaymentTests.cs`; modify every test that records a sale over HTTP, `AuditWriteRouteGuardTests`, `SortingTests`

**Produces:** `PaymentMethod` enum; `Sale.PaymentMethod`, `Sale.PaymentReference`; `SalePayment.Parse(string?)`, `SalePayment.Label(PaymentMethod?)`; `SaleDto`/`SaleSummaryDto` fields `paymentMethod`, `paymentReference` (summary: method only); `PUT /api/admin/sales/{id}/payment` with `{ paymentMethod, paymentReference }` -> `SaleDto`; `GET /api/admin/sales?payment=<method>|none&sort=payment`.

- [ ] **Step 1: Write the failing tests** in `SalePaymentTests` (arrange with `SalesSupport.ArrangeAsync`, walk-in requests as in `WalkInSaleTests`):
  - each way of recording: no method -> 400 `paymentMethod` "Choose how it was paid."; `"Cheque"` and `"1"` -> 400 "Paid by must be Cash, GCash, Maya, Card, BankTransfer or Other."; a 61-character reference -> 400 `paymentReference` "Reference number must be 60 characters or fewer."; GCash with `" 123 "` comes back `GCash` and `123`; Cash with a reference comes back with a null reference.
  - a walk-in sale sent twice with another method the second time keeps the first method.
  - `PUT payment`: Owner changes Cash to GCash with a reference, reads it back, and one `sale.payment_changed` audit entry holds both values before and after; the same values again return 200 and add no entry; a sale with a null method (set with `WithDbAsync`) can be given one; a voided sale -> 409 "This sale is voided, so its payment cannot be changed."; an unknown id -> 404; Staff -> 403; missing method -> 400.
  - list: `payment=gcash` gives only GCash sales, `payment=none` only sales without a method, `payment=x` -> 400 on `payment`; `sort=payment` both ways with "not recorded" last either way.
- [ ] **Step 2: See them fail** (they do not compile yet: fine).
- [ ] **Step 3: Domain and mapping**

```csharp
namespace MedicalDepot.Domain.Sales;

/// <summary>How a sale was paid, as staff recorded it. The app takes no payment itself.</summary>
public enum PaymentMethod { Cash = 1, GCash = 2, Maya = 3, Card = 4, BankTransfer = 5, Other = 6 }
```

On `Sale`: `PaymentMethod? PaymentMethod` (doc: null on a sale recorded before this was asked) and `string? PaymentReference` (doc: never set for cash). In `AppDbContext`: method `HasConversion<string>().HasMaxLength(20)`, reference `HasMaxLength(60)`, check constraint `CK_Sales_PaymentReference`: `"PaymentReference" IS NULL OR ("PaymentMethod" IS NOT NULL AND "PaymentMethod" <> 'Cash')`. Create the migration with the repo's `dotnet ef` (see README); it must only add columns and the constraint.

- [ ] **Step 4: The shared rules**

```csharp
/// <summary>What recording a sale and correcting its payment check about how it was paid.</summary>
internal static class SalePayment
{
    public const int MaxReferenceLength = 60;
    public const string MissingMessage = "Choose how it was paid.";
    public const string UnknownMessage = "Paid by must be Cash, GCash, Maya, Card, BankTransfer or Other.";

    /// <summary>The method with this name (any case), or null. Numbers are not accepted.</summary>
    public static PaymentMethod? Parse(string? text) =>
        Enum.GetValues<PaymentMethod>()
            .Where(m => string.Equals(m.ToString(), text, StringComparison.OrdinalIgnoreCase))
            .Select(m => (PaymentMethod?)m).FirstOrDefault();

    /// <summary>The method and reference to store; what is wrong goes into <paramref name="errors"/>. Cash has no reference.</summary>
    public static (PaymentMethod? Method, string? Reference) Read(string? method, string? reference, ValidationErrors errors)
    {
        var parsed = Parse(method);
        if (string.IsNullOrWhiteSpace(method)) errors.Add("paymentMethod", MissingMessage);
        else if (parsed is null) errors.Add("paymentMethod", UnknownMessage);
        var kept = parsed == PaymentMethod.Cash || string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (kept?.Length > MaxReferenceLength)
            errors.Add("paymentReference", $"Reference number must be {MaxReferenceLength} characters or fewer.");
        return (parsed, kept);
    }

    public static string Label(PaymentMethod? method) => method switch
    {
        null => "Not recorded",
        PaymentMethod.BankTransfer => "Bank transfer",
        { } m => m.ToString(),
    };
}
```

`RecordSaleRequest` and `WalkInSaleRequest` get trailing `string? PaymentMethod = null, string? PaymentReference = null`. Both use cases call `Read` with the other validation (before the transaction) and set the two fields. `SaleDto` gets both as trailing members, `SaleSummaryDto` the method.

- [ ] **Step 5: `ChangeSalePayment(IAppDbContext db, IAuditLog audit)`**, `ExecuteAsync(Guid saleId, SalePaymentRequest request, CurrentUser user)`. Validate, then follow `VoidSale`: product ids (none -> NotFound), transaction, product locks in id order, read the sale after the locks so a concurrent void is seen. Unchanged values return the sale without an audit entry. Audit `sale.payment_changed`, summary `Changed the payment of <what> from <old label> to <new label>` where `<what>` is worded as in `VoidSale` (share that wording instead of copying it), with `ChangeSet` fields `paymentMethod` and `paymentReference`. Only a reference changed: summary `Changed the payment reference of <what>`.
- [ ] **Step 6: List** filter `payment` and sort column `payment` (nulls last both ways). Route `manage.MapPut("/{id:guid}/payment", ...)`; add it to `AuditWriteRouteGuardTests`.
- [ ] **Step 7: Existing tests:** give every recorded sale `PaymentMethod: "Cash"`. Find them with `grep -rn "new RecordSaleRequest\|new WalkInSaleRequest\|/sale\"" backend/tests`, including anonymous-object bodies.
- [ ] **Step 8: Run** `SalePaymentTests`, and every class changed in step 7. All pass. Commit `feat(api): record and correct how a sale was paid`.

---

### Task 2: Cash count (API)

**Files:**
- Create: `Domain/Sales/CashCount.cs`, `Application/Sales/{CashLedger,CashCountDto,GetTodaysCashCount,SaveCashCount,ListCashCounts}.cs`, `Api/Endpoints/CashCountEndpoints.cs`, migration `AddCashCounts`
- Modify: `IAppDbContext`, `AppDbContext`, `Application/DependencyInjection.cs`, `Api/Program.cs`, `Domain/Settings/SettingDefinitions.cs`
- Test: create `backend/tests/MedicalDepot.Api.Tests/CashCountTests.cs`; modify `AuditWriteRouteGuardTests`, `RbacTests`, `SortingTests`, any test that counts or lists the built-in settings

**Consumes:** Task 1.
**Produces:** the routes below; `CashLedger.ByDayAsync(db, from, to) -> Dictionary<DateOnly, CashSums>`; `CashCountDto.From(CashCount, CashSums)`.

- [ ] **Step 1: Entity**

```csharp
/// <summary>One Philippine day's count of the cash drawer. The sums it was compared with are kept, so a later change to a sale shows.</summary>
public class CashCount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    /// <summary>1 for the first count of the day, one more for each recount. Also the concurrency token.</summary>
    public int Attempt { get; set; } = 1;
    public int Bills1000 { get; set; }
    public int Bills500 { get; set; }
    public int Bills200 { get; set; }
    public int Bills100 { get; set; }
    public int Bills50 { get; set; }
    public int Bills20 { get; set; }
    public decimal Coins { get; set; }
    public decimal StartingCash { get; set; }
    public decimal CashOut { get; set; }
    public string? CashOutReason { get; set; }
    public decimal CashSales { get; set; }
    public decimal Refunds { get; set; }
    public string CountedBy { get; set; } = "";
    public DateTimeOffset CountedAt { get; set; }

    public decimal Counted => 1000m * Bills1000 + 500m * Bills500 + 200m * Bills200 + 100m * Bills100 + 50m * Bills50 + 20m * Bills20 + Coins;
    public decimal Expected => StartingCash + CashSales - Refunds - CashOut;
    public decimal Difference => Counted - Expected;
}
```

Mapping: `Date` column type `date` with a unique index, `Attempt` `IsConcurrencyToken()`, money `HasPrecision(18, 2)`, reason 200, counted by 200 required.

- [ ] **Step 2: Setting** `SettingNames.CashCountStartingCash = "cash_count_starting_cash"`, default `"0"`, `SettingKind.Decimal`, 0 to 1,000,000, remark "Cash in the drawer at the start of the day. Prefills the cash count." The seeder adds it.
- [ ] **Step 3: Write the failing tests** (clock via `ReportsSupport.HostAt` with `MutableClock`; write sales directly with chosen `SoldAt`, `VoidedAt`, `PaymentMethod` as `ReportsSalesTests` does):
  - before a count, `GET today` gives the date, the setting's starting cash and `count: null`, and the raw JSON has no `expected`, `cashSales` or `refunds`.
  - the sum: cash today 500 (made) + 300 (made and voided today) + 200 cash sold yesterday, voided today + GCash 999 + a sale with no method 111, starting 1000, cash out 50 -> cash sales 800, refunds 500, expected 1250. A discounted cash sale counts what was charged. A sale at 23:59 the day before (Philippine time) is not in it; one at 00:00 is.
  - bills and coins add up; 0 bills and 0 coins is a valid count.
  - validation, by key: `startingCash` missing "Enter the starting cash."; negative, over 9,999,999.99 or three decimals on `coins`, `startingCash`, `cashOut` "Enter an amount of 0 or more, with at most two decimals."; bills outside 0 to 9999 "Enter a whole number from 0 to 9,999."; `cashOut` > 0 without a reason -> `cashOutReason` "Say what the cash was for."; reason over 200 -> "Must be 200 characters or fewer."; a reason with no cash out is dropped.
  - recount with `replaces: 1` updates the same row to attempt 2; with no or an old `replaces` -> 409 "Someone already counted today. Check their count first." and nothing changes; two first counts at the same moment leave one row, one 200 and one 409; a `date` other than today -> 409 "The day has changed. Count today's cash."
  - a cash sale recorded, voided or changed to GCash after the count: `salesChanged` true, `differenceNow` new, `difference` as saved. Without a change: false and equal.
  - audit: `cash.counted`, then `cash.recounted` whose changes hold each changed figure before and after.
  - list: never today's; Staff (no `sales`) -> 403; newest first; sort by date, expected, counted, difference, countedBy; `from`/`to` inclusive; bad date and `from` after `to` -> 400; paged. Staff may `GET` and `PUT` today; a caller without `record_sales` -> 403.
- [ ] **Step 4: The sums**

```csharp
/// <summary>Cash that came in and went back on one day, by the sales on record now.</summary>
internal readonly record struct CashSums(decimal Sales, decimal Refunds);

internal static class CashLedger
{
    /// <summary>Per Philippine day; a day without cash is absent (use the default, zeros). One query, so both sums see the same sales.</summary>
    public static async Task<Dictionary<DateOnly, CashSums>> ByDayAsync(IAppDbContext db, DateOnly from, DateOnly to)
    {
        var (start, end) = (SalesDays.StartOf(from), SalesDays.StartOf(to.AddDays(1)));
        var rows = await db.Sales.AsNoTracking()
            .Where(s => s.PaymentMethod == PaymentMethod.Cash
                && ((s.SoldAt >= start && s.SoldAt < end) || (s.VoidedAt >= start && s.VoidedAt < end)))
            .Select(s => new { s.SoldAt, s.VoidedAt, Total = s.Lines.Sum(l => l.Quantity * l.UnitPrice - l.VatRemoved - l.DiscountAmount) })
            .ToListAsync();
        var sums = new Dictionary<DateOnly, CashSums>();
        void Add(DateTimeOffset at, decimal sales, decimal refunds)
        {
            if (at < start || at >= end) return;
            var day = PhilippineTime.DateOf(at);
            var sum = sums.GetValueOrDefault(day);
            sums[day] = new CashSums(sum.Sales + sales, sum.Refunds + refunds);
        }
        foreach (var row in rows)
        {
            Add(row.SoldAt, row.Total, 0);
            if (row.VoidedAt is { } voidedAt) Add(voidedAt, 0, row.Total);
        }
        return sums;
    }
}
```

- [ ] **Step 5: DTOs and use cases**

```csharp
public record CashCountDto(
    DateOnly Date, int Attempt, int Bills1000, int Bills500, int Bills200, int Bills100, int Bills50, int Bills20, decimal Coins,
    decimal StartingCash, decimal CashOut, string? CashOutReason, decimal CashSales, decimal Refunds,
    decimal Expected, decimal Counted, decimal Difference, string CountedBy, DateTimeOffset CountedAt,
    bool SalesChanged, decimal DifferenceNow); // From(count, now): changed = the two sums differ; DifferenceNow = Counted - (StartingCash + now.Sales - now.Refunds - CashOut)

/// <param name="Count">Null while today is not counted. The expected amount is not in this answer on purpose: count first.</param>
public record TodaysCashCountDto(DateOnly Date, decimal DefaultStartingCash, CashCountDto? Count);

public record CashCountRequest(
    DateOnly Date, int? Replaces, int Bills1000, int Bills500, int Bills200, int Bills100, int Bills50, int Bills20,
    decimal Coins, decimal? StartingCash, decimal CashOut, string? CashOutReason);
```

`SaveCashCount(db, clock, audit)`: validate; read the clock once; date check; load the row; `existing?.Attempt != request.Replaces` -> conflict; compute the sums; set the fields (`Attempt++` on a recount); audit; save. `DbUpdateConcurrencyException` and a unique violation (`DbErrors.IsUniqueViolation`) both become the "already counted" conflict. Summary: `Counted <counted> cash: <short by X|over by X|matches>` / `Counted the cash again: ...`; `ChangeSet` over every figure on a recount.
`ListCashCounts`: `Date < today`, `Paging`, `Sorting` with the computed columns spelled out as expressions, ties newest first; the "now" sums with one `ByDayAsync(day, day)` per row of the page.

- [ ] **Step 6: Routes** in `CashCountEndpoints` (`MapCashCounts`, called after `MapSales`): group `/api/admin/cash-counts` needing `record_sales`; `GET /today`, `PUT /today`, `GET /` with `.RequirePermission(Permissions.Sales)`. Add the PUT to `AuditWriteRouteGuardTests`.
- [ ] **Step 7: Run** `CashCountTests`, the guard, RBAC, sorting and settings classes, and `MedicalDepot.Architecture.Tests`. Commit `feat(api): end-of-day cash count`.

---

### Task 3: Payments and cash count in the sales reports (API)

**Files:** Modify `Application/Reports/{SalesReportDtos,GetDailySales,GetSalesDay}.cs`; test `ReportsSalesTests.cs`.

**Consumes:** `CashLedger.ByDayAsync`, `CashCountDto.From`.
**Produces:**

```csharp
/// <param name="Method">Null for sales without a recorded method.</param>
public record PaymentRow(string? Method, int SalesCount, decimal Total);
public record DayCashDto(decimal Difference, decimal DifferenceNow, bool SalesChanged);
// DailySalesRow: + DayCashDto? Cash (null = not counted).  DailySalesDto: + List<PaymentRow> Payments
// DaySaleRow: + string? PaymentMethod, string? PaymentReference.  SalesDayDto: + List<PaymentRow> Payments, CashCountDto? CashCount
```

- [ ] **Step 1: Failing tests:** payments per method for a range and a day, in the fixed order, only methods that have sales, "not recorded" last; voided sales left out; the totals add up to Revenue; each day's cash (null when not counted, short, matching, changed after); a day with a count but no sales still returns its count; the sale rows carry method and reference.
- [ ] **Step 2: Implement.** One shared `SalesDays.Payments(IReadOnlyCollection<Sale>)`. The range reads its counts in one query and its sums with one `ByDayAsync(from, to)` (skip it when nothing was counted).
- [ ] **Step 3: Run** `ReportsSalesTests`. Commit `feat(api): payments and cash count in the daily sales report`.

---

### Task 4: Payment on the sale screens

**Files (in `frontend/src/features/sales`):**
- Create: `payment.ts`, `PaymentFields.tsx`, `ChangePaymentModal.tsx`, `payment.test.ts`, `ChangePaymentModal.test.tsx`
- Modify: `types.ts`, `labels.ts`, `api.ts`, `index.ts` (export `paymentLabel`), `NewSalePage.tsx`, `MarkSoldModal.tsx`, `SalePage.tsx`, `SaleDetails.tsx`, `SaleSlip.tsx`, `SalesPage.tsx`, `shared/styles/global.css`, their tests, and any fixture elsewhere that builds a `Sale` or `SaleSummary`

**Consumes:** Task 1's API.
**Produces:** `type PaymentMethod`, `paymentLabels: Record<PaymentMethod, string>`, `paymentLabel(method: PaymentMethod | null): string`.

- [ ] **Step 1: Failing tests:** see the behaviours below, one test each.
- [ ] **Step 2: `payment.ts`**

```ts
export interface PaymentForm { method: PaymentMethod | ''; reference: string; received: string }
export const emptyPaymentForm: PaymentForm = { method: '', reference: '', received: '' }
export const PAYMENT_MISSING_MESSAGE = 'Choose how it was paid.'
export const paymentErrorKeys = ['paymentMethod', 'paymentReference']
export const checkPayment = (form: PaymentForm): Record<string, string[]> =>
  form.method ? {} : { paymentMethod: [PAYMENT_MISSING_MESSAGE] }
/** What is sent. Cash received stays on the screen, and cash has no reference. */
export const paymentClaim = (form: PaymentForm) => ({
  paymentMethod: form.method as PaymentMethod,
  ...(form.method !== 'Cash' && form.reference.trim() ? { paymentReference: form.reference.trim() } : {}),
})
/** The change to give back in pesos, 'short' when too little was received, null while there is nothing to say. */
export function changeDue(received: string, total: number): number | 'short' | null {
  const amount = parsePrice(received)
  if (amount === null) return null
  const change = Math.round((amount - total) * 100) / 100
  return change < 0 ? 'short' : change
}
```

- [ ] **Step 3: `PaymentFields`** (`form`, `total`, `errors`, `readOnly`, `onChange(patch, key)`, `idPrefix`): a `fieldset` with legend "Paid by" and the six methods as native radios inside `<label className="chip chip--choice">` in a `.chips` row, wrapping; the input is visually hidden, the label shows checked and `:focus-visible` with `:has()`. An error is linked with `aria-describedby` and sets `aria-invalid` on the radios, so `showErrors` can focus it. Cash shows "Cash received (optional)" and, beside it in a live region, "Change ₱150.00" or "Not enough". Any other method shows "Reference number (optional)", `maxLength` 60. Choosing Cash clears the reference; leaving Cash clears the amount received.
- [ ] **Step 4: Use it** in `NewSalePage` (a card "Payment" after "Discount and invoice") and `MarkSoldModal` (after the discount), merging `checkPayment` into the local checks and the keys into the server errors. `NewSalePage.announce` compares what was sent with what was stored: include the method. Record sale stays enabled; pressing it without a method shows the message and focuses the first pill.
- [ ] **Step 5: Show it.** `SalePage` summary: "Paid by" with the label and, when present, "Reference no. …"; **Change payment** button next to it for `sales` on a sale that is not voided. `SaleDetails`: "Paid by GCash · Reference no. 123". `SaleSlip`: "Paid by GCash" and "Reference no. 123" after the total, nothing when not recorded. `SalesPage`: column "Paid by" (sort key `payment`) after Source, `SelectFilter` "Paid by" with "All payments", the six methods, "Not recorded" (`none`).
- [ ] **Step 6: `ChangePaymentModal`**, modelled on `VoidSaleModal` (focus return, 409 handling, invalidate `['admin']`): title "Change payment", the same pills prefilled (no Cash received), "Save payment", toast "Payment changed.".
- [ ] **Step 7: Run** the changed test files, `npx tsc -b`, `npx eslint src`. Commit `feat(admin): choose, show and correct how a sale was paid`.

---

### Task 5: The Cash count page

**Files:**
- Create in `features/sales`: `cashCount.ts`, `CashCountPage.tsx`, `CashCountForm.tsx`, `CashCountResult.tsx`, `CashCountHistory.tsx`, `CashCountPage.test.tsx`, `cashCount.test.ts`
- Modify: `features/sales/{types,api,index}.ts`, `features/auth/access.ts`, `app/App.tsx`, `app/layouts/AdminNavList.tsx`, `shared/styles/global.css`, `AdminLayout.test.tsx`, `App.test.tsx`

**Consumes:** Task 2's API.
**Produces:** `CashCount` type; `CashCountResult({ count })`; `differenceLabel(difference: number): string` giving "Short ₱20.00", "Over ₱20.00" or "Matches". Exported from `index.ts` for Task 6.

- [ ] **Step 1: Menu.** `ModuleGroup` gains `'Sales'`; the entry becomes `{ permission: 'record_sales', path: '/admin/sales', label: 'Sales list', group: 'Sales' }` followed by `{ permission: 'record_sales', path: '/admin/sales/cash-count', label: 'Cash count', group: 'Sales' }`. In `AdminNavList` two links now share a permission and a path prefix: key items by path, and mark only the longest matching path as current (`/admin/sales/new` and a sale highlight Sales list; the cash count highlights only itself). Tests for both, and that the group opens on arrival. Route `sales/cash-count` inside the `record_sales` block.
- [ ] **Step 2: Failing page tests:** counted total while typing; the form shows no expected amount; starting cash prefilled; each message beside its field and focus on the first; reason required with cash out; after saving, all lines of the sum and the result; matches/short/over; "Count again" prefilled and sending `replaces`; 409 shows the server's sentence and loads the other count; "Sales changed after this count. It is now short by ₱…"; history only with `sales`, expandable row, date filters, sorting, paging; loading and error with Retry.
- [ ] **Step 3: Build it.** Fields keep text as typed and are read with `parsePrice` and a whole-number check (`amounts.ts`); blank bills, coins and cash out are 0. Two columns from 700 px: bills and coins left (label, number box, row total), starting cash, "Cash taken out today", "What it was for" right; "Counted" total and **Save count** below. Page heading "Cash count" with today's date. The request sends the `date` the server gave. Toast "Cash count saved.". Result box: green when it matches, amber when not, always with words, never colour alone. History heading "Earlier counts", columns Date, Expected, Counted, Difference, Counted by; a row's button expands the full `CashCountResult` (pattern: `features/audit/AuditEntryRow.tsx`).
- [ ] **Step 4: Run** the new and changed test files, `tsc`, `eslint`. Commit `feat(admin): end-of-day cash count page`.

---

### Task 6: Payments and cash count on the Daily sales tab

**Files:** Modify `features/reports/{types.ts,DailySalesRange.tsx,DailySalesDay.tsx,salesCsv.ts,reportsFixtures.ts}`, `shared/styles/global.css` (print), `DailySalesReport.test.tsx`; create `features/reports/PaymentsTable.tsx`.

**Consumes:** Task 3's API; `paymentLabel`, `CashCountResult`, `differenceLabel` from `@/features/sales`.

- [ ] **Step 1: Failing tests**, then build:
  - Range: column "Cash count" (`differenceLabel(differenceNow)`, "Not counted" muted), sorted by `differenceNow` with uncounted days last, muted "Sales changed after this count" when so, and an empty total cell; a **Payments** section under the table (Paid by, Sales, Total), "No sales in these dates." when empty.
  - Day: Sales table column "Paid by"; **Payments** section with **Export payments CSV** (`payments-<day>.csv`); **Cash count** section with `CashCountResult` or "Not counted.". A day without sales but with a count still shows the count.
  - CSV: `daily-sales` gets "Cash difference" (`differenceNow`, blank when not counted, blank in the total row); `sales-<day>` gets "Paid by" and "Reference".
  - Print: the new sections print; the wider tables still fit A4 portrait.
- [ ] **Step 2: Run** `DailySalesReport.test.tsx`, `ReportsPage.test.tsx`, `tsc`, `eslint`. Commit `feat(admin): payments and cash count on the daily sales report`.

---

### Task 7: Documentation

**Files:** `README.md`, `docs/architecture/backend.md`, `docs/architecture/frontend.md`, `docs/testing/phase1-manual-test-plan.md` (the number and list of built-in settings, the sales and report cases, new cases for payment and cash count including the printed slip and a phone).

- [ ] **Step 1:** Update each where sales, the daily report, the menu, the routes or the settings are described. Match the code, not this plan. Commit `docs: payment methods and cash count`.
