# Sales: design

Date: 2026-12-14. Status: draft for review.

## Goal

Let staff record that an inquiry turned into a sale that was paid for outside the app, so stock goes down by itself and
the owner can see revenue and profit on the dashboard. There is no payment gateway and no receipt handling in this
version. An inquiry is interest; a sale is a separate, deliberate record made from it.

## Decisions

| # | Decision |
|---|----------|
| 1 | Sales come from inquiries only. There are no walk-in sales (no sale without an inquiry). |
| 2 | A sale is its own record (`Sale` and `SaleLine`). Each line freezes the unit price and the unit cost at the moment of sale, so later price edits never rewrite history. |
| 3 | Recording a sale writes one `Sold` stock movement per line, saves the sale and closes the inquiry, all in one transaction. Not enough stock for any line fails the whole sale and names the product. |
| 4 | The inquiry status stays `Closed` (no new `InquiryStatus`). A sold inquiry is a closed inquiry that has a completed sale, so **Open inquiries** keeps counting correctly. |
| 5 | A mistaken sale is **voided** with a reason: `Returned` movements put the stock back, the sale drops out of every total, and the inquiry stays closed. A new sale can be recorded afterwards. |
| 6 | New permission `sales` (label "Sales"): void a sale and see Revenue and Profit. Default grant: **Owner** (SuperAdmin has it in code). Not SuperAdmin-only; the Roles page can grant it to other roles. |
| 7 | "Mark as sold" needs only `inquiries`, so staff can record sales without seeing cost prices. The staff member's name is saved on the sale. |
| 8 | Dashboard period choices are fixed: Today, 7 days, This month (default), All time. Days and months are Philippine time. No new System Config setting. |
| 9 | Read model only on the dashboard: totals are computed from `Sales` and `SaleLines`, nothing is stored as a running total. |

## Data

`Sale`
- `Id`, `InquiryId` (FK to `Inquiries`), `Status` (`Completed` or `Voided`, stored as a string like the other enums),
  `SoldAt`, `SoldBy`, `VoidedAt?`, `VoidedBy?`, `VoidReason?` (up to 500 characters).
- A **partial unique index** on `InquiryId` where `Status = 'Completed'`: an inquiry has at most one completed sale, but may
  be sold again after a void.
- `Status` is the hook for a later receipt step (pending, rejected); nothing else would change shape.

`SaleLine`
- `Id`, `SaleId`, `ProductId`, `ProductName` (snapshot), `Quantity` (whole, 1 to 999), `UnitPrice` and `UnitCost`
  (`numeric(12,2)`, the same type as `Product.Price`).

Migration `AddSales` creates both tables and the index, and inserts `("Owner","sales")` into `RolePermissions` once (the
seeder never re-adds grants, so a role emptied by the SuperAdmin stays emptied).

## Recording a sale

1. `GET /api/admin/inquiries/{id}/sale-draft` (permission `inquiries`) returns the inquiry's lines with the product's current
   price and stock on hand: `{ items: [{ inquiryItemId, productId, productName, quantity, unitPrice, onHand }] }`. The dialog
   uses it to prefill and to warn about a shortage before submitting. 404 for an unknown inquiry.
2. `POST /api/admin/inquiries/{id}/sale` (permission `inquiries`), body
   `{ lines: [{ inquiryItemId, quantity, unitPrice }] }`, returns `201` with the sale.
   - A line with quantity `0` is dropped (the customer did not buy it). At least one line must remain, else a 400 keyed `lines`.
   - Quantity is a whole number 0 to 999; unit price is 0 or more with at most two decimals. Errors are keyed
     `lines[i].quantity` and `lines[i].unitPrice`.
   - An inquiry that already has a completed sale is a `409` ("This inquiry is already sold.").
   - Any status may be sold (a closed inquiry whose customer pays later can still be recorded); the inquiry ends `Closed`.
3. In one transaction: lock each product row **in ascending id order** (so two sales cannot deadlock), check on hand
   (`onHand < quantity` gives a `409` "Not enough stock for {product}. On hand: {n}."), write the `Sold` movement with the note
   `Sale of inquiry {inquiry short id}`, copy `Product.Price` overridden by the entered unit price and `Product.CostPrice` into
   the line, save the sale, set the inquiry to `Closed`.
4. The movement reuses the stock ledger rules of `RecordStockMovement` (negative quantity for `Sold`, never below zero);
   the shared part is extracted rather than copied.

Other inquiry rules:
- **Reopen** is refused for an inquiry with a completed sale (`409`, "Void the sale before reopening this inquiry."), both on
  the single-inquiry and the bulk status endpoint, and the page hides the action. The bulk endpoint refuses the whole batch
  if any inquiry in it is sold, naming the count.
- **Close** without a sale stays as it is today ("closed, not sold").
- The inquiry DTO gains `sale: { id, status, total, soldAt, soldBy, lines[] } | null` for the completed sale only.

## Voiding a sale

`POST /api/admin/sales/{id}/void` (permission `sales`), body `{ reason }` (required, 1 to 500 characters after trimming).
- In one transaction: one `Returned` movement per line (note `Void of sale of inquiry {short id}`), then `Status = Voided`,
  `VoidedAt`, `VoidedBy`, `VoidReason`.
- Voiding a sale that is already voided is a `409`; an unknown sale is a `404`.
- The inquiry stays `Closed`; it can then be reopened or sold again.

## Dashboard

`GET /api/admin/sales/summary?period=today|7d|month|all` (permission `sales`, default `month`; a bad value is a 400 keyed
`period`):
`{ period, from, revenue, cost, profit, margin, salesCount }` over **completed** sales whose `SoldAt` falls in the window.
- `revenue` = sum of `Quantity * UnitPrice`; `cost` = sum of `Quantity * UnitCost`; `profit = revenue - cost`;
  `margin = profit / revenue` as a fraction (`null` when revenue is 0).
- Today is the current Philippine day; 7 days is the current Philippine day and the six before it; This month is the
  Philippine calendar month so far; All time has no `from`.
- The dashboard page shows **Revenue**, **Profit** (with the margin as a hint) and **Sales** cards with a period selector,
  only for a user who holds `sales` (the page reads `permissions` from `/api/auth/me`). The existing summary endpoint
  stays under `dashboard` and is unchanged.
- **Inventory value (cost / retail)** keeps meaning stock on hand. A sold item leaves it and appears under Revenue, so the
  two never double-count.

## Front end

- `features/sales` (new slice): API client, types, `MarkSoldModal`, `SaleDetails` (lines, total, who and when, and a
  **Void sale** button for `sales` holders with a reason dialog), `SalesSummary` (the three dashboard cards and selector).
  Slice boundaries stay as they are: `sales` may import only `auth` and `shared`; the dashboard and inquiries pages render
  its exported components.
- Inquiry row: a **Mark as sold** action beside Close (hidden when the inquiry already has a completed sale), and a **Sold**
  badge plus the sale details for a sold inquiry. **Reopen** is hidden for a sold inquiry.
- `MarkSoldModal`: one row per inquiry item with quantity and unit price inputs (prefilled from the draft), a line total, an
  overall total, an inline warning where quantity exceeds stock on hand, server errors mapped onto the rows, and a **Record
  sale** button. Cost prices are never sent to or shown in this dialog.
- Money uses `formatMoney` (pesos).

## Access

- `Permissions.Sales = "sales"`, `new(Sales, "Sales", "Void sales and see revenue and profit.")`, registered after `Inquiries`
  (the order is the menu and Roles-matrix order). It is not a sidebar page, so it adds no menu item; it appears on the Roles
  page as a module.
- Routes: the sale-draft and record-sale routes sit under `inquiries`; the void and summary routes sit under `sales`. The
  RbacTests route table lists every route.

## Testing

Application (fakes): lines are frozen with the entered price and the product's cost; quantity 0 lines are dropped; not enough
stock rolls back everything (no movement, no sale, inquiry status unchanged) and names the product; a second completed sale
for one inquiry is refused; void restores stock exactly and excludes the sale from the summary; a voided inquiry can be sold
again; reopening a sold inquiry is refused, singly and in bulk; summary periods and margin (including zero revenue); the
Philippine day and month boundaries.

Api (real PostgreSQL): the route and permission table; record then void end to end with the stock count checked in between;
two parallel sales of the last unit leave exactly one winner; the partial unique index holds; Owner has `sales` by default and
Staff and Investor do not.

Front end: the dialog prefills, validates and maps server errors; a shortage warning shows; the Sold badge and details show and
Reopen disappears; Void needs `sales` and a reason; the dashboard cards appear only with `sales` and the selector refetches.

Docs: README (Sales section and permission table), architecture notes (backend and frontend), manual test cases (record,
shortage, void, reopen refusal, dashboard figures and periods, permission split).

## Out of scope

Receipt upload and approve or reject; payment gateways; partial refunds and returns of single lines; walk-in sales without an
inquiry; a sales list or history page; discounts as a separate concept (an edited unit price is the discount); editing a
recorded sale (void and record again); exporting sales.

## Dependencies

- The dashboard period uses the `PhilippineTime` helper that exists on `feature/reports` (not yet on `master`).
- The permission and the Roles module list are affected by `feature/custom-roles` (the new module appears as one more row
  in the role detail checklist; `RolePermissions` has no foreign key, so the migration is unaffected).
- Start the implementation branch after those two are integrated, or carry the helper over if reports is not.
