# Daily sales report with CSV and print/PDF export: design

Date: 2026-12-25. Status: awaiting review. Roadmap phase 3.

## Goal

Let the Owner see what was sold day by day, open one day to see its detail, and take it out of the app as a CSV file or a
printed or saved PDF page.

## Decisions

| # | Decision |
|---|----------|
| 1 | A fifth tab on **Reports**, **Daily sales** (`?report=sales`). |
| 2 | Needs both the **Reports** and the **Sales** permission, in the page and in the API, because it shows cost and profit. Without **Sales** there is no tab. |
| 3 | A date range with one row per day; clicking a day opens its detail. |
| 4 | CSV is built in the browser, as the other reports do. PDF is the browser's own Print, then Save as PDF. No new library. |
| 5 | Nothing new is stored. Every figure is computed from the sales and their lines. No migration. |

## Figures

Days are Philippine calendar days, by the time the sale was made. **Voided sales are left out of every total.** Per day:

| Column | Meaning |
|---|---|
| Sales | Number of completed sales |
| Revenue | Sum of `quantity x unit price - VAT removed - discount`, the same revenue as the Dashboard |
| VAT removed | VAT taken out of senior/PWD discounted lines |
| Discount | The 20% taken off those lines |
| Cost | Sum of `quantity x unit cost` as frozen on the line |
| Profit | Revenue minus cost |

A total row sums the range. A day with no sales is listed with zeros.

## Range view

- **From** and **To** date pickers (the shared `DatePicker`). Default: the last 7 days ending today. Both days are included.
- At most 92 days, From not after To, To not after today. Anything else shows a message under the pickers and loads nothing.
- Days newest first. The date is a link to that day.
- The period buttons of the other tabs do not show here.
- The address holds `from`, `to` and `day`, so refresh and Back keep your place.

## Day view

Opened with `?report=sales&day=yyyy-MM-dd`, with a link back to the range. In order:

1. **Totals:** the six figures above.
2. **Sales:** every sale of the day, oldest first: time, customer, source, discount type, total, sold by. A voided sale is
   listed, marked **Voided**, and not counted. The time links to the sale for a user who can open it (`record_sales`).
3. **Items sold:** per product: quantity, revenue, cost, profit, highest revenue first. Voided sales are left out. A product
   renamed during the day shows its latest name on a sale that day.
4. **Discounts and VAT:** for Senior citizen and for PWD: number of sales, VAT removed, discount given.

The list is not paged, so that printing gets all of it.

The claimant's name and ID number are **not** shown or exported here. They stay on the sale itself.

## Export

| Where | Button | File or page |
|---|---|---|
| Range view | Export CSV | `daily-sales-<from>-to-<to>.csv`: the day rows and the total row |
| Day view | Export sales CSV | `sales-<day>.csv`: every sale, with a Status column |
| Day view | Export items CSV | `items-<day>.csv` |
| Both | Print / Save as PDF | What is on screen |

CSV goes through `features/reports/csv.ts`, which already guards against formula injection. Money is written as plain numbers.

A printed page carries the store name (when set), the title, the dates and when it was printed. The menu, top bar, tabs,
date pickers and buttons are left off, and tables print as tables, not as the phone's cards. These print rules apply only
to this report, so the sales slip prints as before.

## API

Both under `/api/admin/reports`, both requiring `reports` and `sales`:

- `GET /sales?from=yyyy-MM-dd&to=yyyy-MM-dd` returns the day rows (every day of the range) and the total.
- `GET /sales/{day}` returns that day's totals, sales, items and discount summary.

A bad or missing date, `from` after `to`, a day in the future or a range over 92 days is a 400 with a field error.

The queries live in `Application/Reports` and reuse `PhilippineTime`.

## Front end

The components and calls live in `features/reports`. It takes the source and discount labels from `features/sales`
through its `index.ts`, a new slice edge `reports -> sales` to record in the lint rules and `docs/architecture/frontend.md`.
`sales` does not depend on `reports`, so there is no cycle.

Loading, empty, error with Retry and the phone layout work as on the other reports.

## Testing

- **API:** day boundaries at Philippine midnight; voided sales left out of totals and marked in the list; empty days
  present; figures match the Dashboard's summary for the same days; discount figures by type; each 400; 401 and 403,
  including a role holding only one of the two permissions.
- **Front end:** tab shown only with both permissions; date rules; opening a day and going back; CSV rows; the Print button.
- **By hand:** print preview and Save as PDF of both views, and the sales slip still printing alone.

## Limits

- Voiding a sale later changes that day's totals, so an older printout may no longer match.
- "VAT removed" covers only discounted lines. It is not the VAT collected, so this is not a tax report.
- There is no cash or e-wallet breakdown: a sale does not record how it was paid.

## Not included

Payment methods, end-of-day cash count, scheduled or emailed reports, a server-made PDF file, charts, filters by source or
seller.
