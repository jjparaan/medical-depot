# Payment methods and end-of-day cash count: design

Date: 2026-12-25. Status: approved. Roadmap phase 3.

## Goal

Record how each sale was paid, and at closing compare the cash in the drawer with what the app expects. This is record
keeping only: the app does not take payments and connects to no bank or e-wallet.

## Decisions

| # | Decision |
|---|----------|
| 1 | One payment method per sale. No split payments. |
| 2 | Every recorded sale is already paid. No paying later. |
| 3 | One cash count a day for the whole store, not per person or shift. |
| 4 | Staff count bills and coins; the app adds them up. |
| 5 | The expected amount is hidden until the count is saved. |
| 6 | The list of methods is fixed in code: Cash, GCash, Maya, Card, Bank transfer, Other. |

**Confirmed with the design:**

- Voiding a cash sale means the cash was given back **on the day of the void**.
- A day can be counted only on that day. A missed day stays "Not counted".

## Payment on a sale

- **Paid by** is required on New sale and on Mark as sold. Nothing is preselected. Missing: "Choose how it was paid."
- It is shown as a row of pills that wrap, used as one choice (a radio group for keyboard and screen readers).
- **Cash:** an optional **Cash received** shows the change, or "Not enough" when it is below the total. It is a helper only:
  it is not sent, not saved and never blocks recording.
- **Any other method:** an optional **Reference number**, up to 60 characters, saved with the sale. Changing the method to
  Cash clears it.
- Shown on the sale page, the inquiry's sale details, and the printed slip ("Paid by GCash", with the reference when given).
- The Sales list gets a **Paid by** column, sortable, and a **Paid by** filter (each method, and Not recorded).

**Older sales** have no method. They show "Not recorded" and count in no method and in no cash count.

**Correcting a mistake:** someone with the **Sales** permission can open **Change payment** on the sale page (a modal) and
change the method and reference. A voided sale cannot be changed. An older sale can be given a method this way. Saving the
same values changes and records nothing.

## Cash count

### Page

**Sales** in the menu becomes a collapsible group with **Sales list** and **Cash count** (`/admin/sales/cash-count`). It needs
**Record sales**. Days are Philippine calendar days.

**Before today's count,** the page asks for:

| Field | Rule |
|---|---|
| ₱1000, ₱500, ₱200, ₱100, ₱50, ₱20 | How many of each: whole number, 0 to 9,999. Blank is 0 |
| Coins | One amount: 0 or more, two decimals. Blank is 0 |
| Starting cash | Required. Prefilled from the setting `cash_count_starting_cash` (default 0) |
| Cash taken out today | An amount, 0 or more. Blank is 0 |
| What it was for | Required when cash was taken out, up to 200 characters |

The counted total updates while typing. The page does not show the expected amount, and the API does not send it.

**After saving,** it shows starting cash, cash sales, refunds, cash taken out, expected, counted, and the result: **Short by**,
**Over by** or **The count matches**, with who counted and when. **Count again** reopens the form with the saved values and
replaces the count when saved. It is available until midnight.

If someone else saved a count in the meantime, saving is refused: "Someone already counted today. Check their count first."
The page then loads that count. A form left
open past midnight is refused as well: "The day has changed. Count today's cash."

### Sum

```
cash sales = total of cash sales made that day, voided ones included
refunds    = total of cash sales voided that day, whenever they were made
expected   = starting cash + cash sales - refunds - cash taken out
difference = counted - expected
```

A cash sale made and voided on the same day therefore cancels out, and one voided later lowers the day of the void, when the
cash left the drawer, and not the day it was sold. Totals are what the customer paid, after any senior/PWD discount.

### Changes after a count

The count keeps the cash sales and refunds it was compared with. If the same sums differ now (a sale made after counting, a void, a
corrected method), the page and the report say "Sales changed after this count", with the new difference. The saved
count is not altered.

### Earlier counts

Someone with the **Sales** permission also sees a table of counts below today's: date, expected, counted, difference, counted by. Newest
first, sortable, with From and To filters, paged. A row expands to show the full count. Others see only today's.

## Daily sales report

- **Range view:** a **Cash count** column on each day: "Short ₱20.00", "Over ₱20.00", "Matches" or "Not counted". When sales changed
  after the count, this is the up-to-date difference, marked "Sales changed after this count". Below the table,
  **Payments**: number of sales and total per method for the range.
- **Day view:** a **Payments** table and the day's cash count. The Sales table gets **Paid by**.
- Payments leave out voided sales, like every total in this report, so they add up to Revenue. The Cash line can therefore
  differ from the count's cash sales when a sale was voided later.
- **CSV:** `daily-sales` gets a cash difference column (the up-to-date one, empty when not counted); `sales-<day>` gets Paid by and Reference. The day
  view gets **Export payments CSV**, `payments-<day>.csv`. The printed page includes the new parts.

## Data

Two migrations (one per part), adding only:

- `Sales.PaymentMethod` (text, nullable) and `Sales.PaymentReference` (up to 60, nullable). Null method means not recorded.
- `CashCounts`: id, date (unique), attempt (1, then one more per recount), the six bill quantities, coins, starting cash, cash out and its reason, cash sales and
  refunds at the time, counted by, counted at. Counted, expected and difference are computed, not stored.
- The setting `cash_count_starting_cash` (0 to 1,000,000), added by the existing seeder.

## API

| Route | Permission | Notes |
|---|---|---|
| The two existing routes that record a sale | as now | Take `paymentMethod` (required) and `paymentReference` |
| `PUT /api/admin/sales/{id}/payment` | `sales` | 409 for a voided sale |
| `GET /api/admin/cash-counts/today` | `record_sales` | The default starting cash, and the count or null. Never the expected amount before a count |
| `PUT /api/admin/cash-counts/today` | `record_sales` | Carries the date and the attempt it replaces, or none; 409 when either is out of date |
| `GET /api/admin/cash-counts` | `record_sales` and `sales` | Paged, sorted, From and To |

Sending a recorded sale again with the same id still changes nothing. Every sum is computed on the server. The sums and the
saved count come from one consistent read of the sales.

**Audit log** (area Sales): `sale.payment_changed` with before and after; `cash.counted` and `cash.recounted` with the counted amount and
difference, and for a recount every changed figure, so earlier attempts stay visible.

## Front end

`features/sales` holds the payment fields, the Change payment modal and the cash count page and exports the method labels
that `reports` needs; no new slice edge. Forms keep errors beside the field; results show as toasts. All screens work on a phone.

## Testing

- **API:** method required and validated on both ways of recording; reference dropped for cash; correction, voided and unchanged cases;
  the sum with same-day voids, later voids, discounts, older sales and Philippine midnight; expected amount absent before a
  count; recount and out-of-date recount; two first counts at once leave one row; "changed after"; report totals adding up to
  Revenue; permissions on each route; audit entries.
- **Front end:** nothing preselected; change and "Not enough"; adding up bills; reason required; result states; Count again;
  list filter and column; report columns and CSV rows; what a user without **Sales** sees.
- **By hand:** the slip and the report printed, the count on a phone.

## Limits

- The app records what staff tell it and cannot check that a GCash or card payment arrived.
- Staff who can see today's sales can add up the cash themselves, so hiding the expected amount deters matching but does not
  prevent it. Recounts are in the audit log.
- Voiding an older sale with no recorded method lowers no cash count, even if it was paid in cash. Give it a method first.
- A sale recorded twice by mistake and voided on a later day looks like a refund that day, though no cash moved.

## Not included

Split payments, paying later and balances, partial refunds, counts per cashier or shift, closing a day so sales can no longer
change, several cash-out entries a day, counting a past day, matching GCash or card totals to statements, a payment gateway.
