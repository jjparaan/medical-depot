# Reports: design

Date: 2026-12-08. Status: draft for review.

## Goal

A **Reports** module in the admin area that tells the owner and investors where customer interest is: which products get
the most inquiries, which of those cannot be supplied, how inquiry volume moves over time, and which open inquiries are
going cold. An inquiry is interest, not a sale, so every figure here is demand, not revenue.

## Decisions

| # | Decision |
|---|----------|
| 1 | Four reports in version 1: most-inquired products, demand vs stock, inquiry volume, open inquiries by age. |
| 2 | New permission `reports` (label "Reports"), registered after `inquiries`. Default grants: **Owner and Investor**; SuperAdmin has it in code. Staff does not. The Roles page can change it. |
| 3 | The date ranges offered are a System Config setting, `report_range_days`, a comma-separated list of whole days (default `7,30,90`). "All time" is always offered. |
| 4 | Read-only. No new tables, no stored report data: everything is computed from `Inquiries`, `InquiryItems`, `Products` and `StockMovements`. |
| 5 | CSV export is built in the browser from the data on screen (no export endpoint). |
| 6 | No chart library: the volume chart is CSS bars with the numbers shown. |

## Access

- `Permissions.Reports = "reports"`, `new(Reports, "Reports", "Inquiry demand and stock reports.")`, placed after `Inquiries`
  (the order is the menu and Roles-matrix order). Not SuperAdmin-only.
- Migration `AddReportsPermission` inserts `("Owner","reports")` and `("Investor","reports")` into `RolePermissions`, once
  (the seeder never re-adds grants, so a role emptied by the SuperAdmin stays emptied).
- All report routes are in one group: `app.MapGroup("/api/admin/reports").RequirePermission(Permissions.Reports)`. The
  RbacTests route table lists every route.

## The range setting

- `SettingNames.ReportRangeDays = "report_range_days"`, default `"7,30,90"`, remarks: "Day ranges offered on the Reports page,
  separated by commas. All time is always offered."
- A new `SettingKind.IntegerList`. A value is valid when it is **1 to 6** whole numbers, each **1 to 3650**, separated by commas
  (spaces allowed). It is stored canonically: sorted ascending, duplicates removed, no spaces (`"90, 7,30,30"` becomes
  `"7,30,90"`). Otherwise the error is "Enter 1 to 6 whole numbers of days from 1 to 3,650, separated by commas."
- `ISystemSettings.GetIntList(name)` returns the parsed list (the definition's default if the stored value is unreadable,
  the same fallback the other getters use).
- The setting is seeded at startup like the other built-ins, so existing databases get it without a migration.
- The **API accepts any range from 1 to 3650 days (or `all`)**, not only the configured ones, so a page that is open while a
  SuperAdmin edits the setting never gets a 400. The setting only decides which choices the page offers.
- `GET /api/admin/reports/options` returns `{ "rangeDays": [7,30,90], "defaultDays": 30 }`. The reader of Reports cannot read
  System Config, so the page needs this. `defaultDays` is the configured value closest to 30 (a tie goes to the larger).

## API (`/api/admin/reports`)

`range` is the query value `7`, `30`, ... (days, 1 to 3650) or `all`; default is `defaultDays`. A bad value is a 400 with an
error keyed `range`. A window of N days is `[now - N days, now]`; the **previous period** is `[now - 2N days, now - N days)`.
All time has no previous period. Inquiries count by `CreatedAt`.

### `GET /top-inquired?range=`

The 20 products with the most inquiries in the window. A product's **inquiries** is the number of distinct inquiries that
include it (any status, Closed included); **units** is the sum of the line quantities. Order: inquiries desc, units desc,
name. Each row: `productId`, `name`, `inquiries`, `units`, `previousInquiries` (null for all time). The name is the product's
current name, or the inquiry-line snapshot when the product no longer exists (then the page shows no link).

### `GET /demand-vs-stock?range=`

Products that were inquired about in the window and are **out of stock** (stock <= 0) or **low** (stock <= reorder level),
at most 50. Stock is the sum of the product's stock movements, the same figure the dashboard uses. Order: out of stock first,
then inquiries desc, units desc, name. Each row: `productId`, `sku`, `name`, `stockOnHand`, `reorderLevel`, `status`
(`Out` or `Low`), `inquiries`, `units`.

### `GET /inquiry-volume?range=`

`total`, `buckets` and `weekdays`. Buckets are **days** when the window is 31 days or less, otherwise **weeks** (Monday
start); all time is weeks starting at the first inquiry. Buckets are zero-filled from the first bucket to the current one.
`weekdays` is the inquiry count for Monday to Sunday over the window. All dates are in **Philippine time (UTC+08:00, a fixed
offset: the country has no daylight saving)**, so an inquiry at 11 pm on Monday counts on Monday. No inquiries in the
window: `total` 0 and empty `buckets`.

### `GET /open-inquiries`

Not range-based (it is about now). Counts of inquiries with status New or Contacted by age: `under1Day`, `1To3Days`,
`3To7Days`, `7DaysOrMore` (a lower bound is inclusive, an upper bound exclusive), plus `oldest`: the 10 oldest open inquiries
(`id`, `customerName`, `status`, `createdAt`, `ageHours`, `itemCount`).

### Structure

One small use-case class per report in `Application/Reports` (`GetTopInquired`, `GetDemandVsStock`, `GetInquiryVolume`,
`GetOpenInquiries`, `GetReportOptions`), plus a `ReportRange` value object that parses `range` and exposes the window and
previous window, and `PhilippineTime` (the fixed offset, one place). Endpoints are thin, as elsewhere. Aggregation is done in
memory after a projected query, like the dashboard, which is fine at shop scale.

## Front end

A `features/reports` slice (`ReportsPage`, one component per report, `csv.ts`, `api.ts`, `types.ts`). Route `/admin/reports`,
a "Reports" link in the admin sidebar shown when the user holds `reports`. The ESLint slice allow-list gets
`reports: ['auth']` (links to products and the inbox are plain URLs).

- A range selector at the top (a group of buttons: the configured day ranges and "All time"), initially `defaultDays`. It
  applies to the first three reports; the aging report says it is not affected.
- **Most inquired**: ranked table (rank, product, inquiries, units, change). The change is an arrow plus the numbers
  ("up from 3", "down from 9", "new" when the previous count is 0), never colour alone. Names link to the product.
- **Demand vs stock**: table with an Out of stock / Low badge, stock and reorder level, inquiries; names link to the product
  so it can be restocked.
- **Inquiry volume**: CSS bars with the count shown on or by each bar, plus the weekday totals. Each bar has an accessible
  label ("12 Nov: 5 inquiries").
- **Open inquiries by age**: four count cards and the oldest list, linking to the inbox.
- Tables become cards on phones, like the Users and System Config tables.
- Each report has **Export CSV** (UTF-8 with a BOM so Excel reads it). Cells that start with `=`, `+`, `-` or `@` are prefixed
  with `'` and quoted, because product and customer names are user-supplied text.
- States per report: loading, error with a Retry button, and an empty message ("No inquiries in this period.").
- The reports load independently, so one failing report does not blank the page.

## Testing

- **API tests (real PostgreSQL, inquiries at controlled dates with the existing mutable clock):** ranking and tie-breaks;
  each range and `all`; previous-period counts; Closed inquiries counted; units vs inquiries (a product on two lines of one
  inquiry counts once); demand-vs-stock thresholds and ordering; a deleted product; Philippine-time day and week
  boundaries; empty data; aging bucket edges; bad `range` is 400; the setting's validation, normalisation and fallback;
  `/options` and its default pick; every route in the RBAC table (Owner, Investor and SuperAdmin allowed; Staff 403;
  anonymous 401); the migration's default grants.
- **Application tests:** `ReportRange` parsing and windows; the default-range choice.
- **Front end:** each report's table, change text, badges, bars and cards; range switching refetches; CSV content and the
  formula-prefix rule; loading, error and empty states; the sidebar link and the route guard; the Roles page tests change
  because the matrix gains a module (24 boxes become 28).

## Docs

README section "Reports" (what each report means, the setting, the upgrade note: one migration, grants for Owner and
Investor), the manual test plan, and the architecture notes.

## Out of scope

Custom date pickers, PDF or emailed reports, scheduled reports, average response time (it needs a status-change timestamp that
is not recorded; a possible follow-up), top customers, category and prescription demand, and stock-movement reports.
