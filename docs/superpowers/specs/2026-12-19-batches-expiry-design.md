# Batches, expiry alerts and a notification bell: design

Status: design approved in chat on 2026-12-19. Two questions were put to the user and answered: (1) a sale picks the
soonest-expiring stock automatically ("trust your recommendation"); (2) the "expiring soon" window is a System Settings
value, not a constant. The 90-day default, the setting ranges and every other decision below are the assistant's judgment
calls and can be changed. The notification bell was added by the user after the design was approved.

## Problem

Stock is a single number per product (the sum of its ledger movements). A pharmacy cannot tell which units expire first,
cannot sell the oldest first, and finds out about expired stock only when someone notices it on a shelf. This adds:

1. **Batches** (a lot number and an expiry date) for products that expire, with sales taking the soonest-expiring stock first.
2. **Expiry alerts**: expired and expiring-soon batches on the dashboard, with a one-click write-off for expired stock.
3. **A notification bell** in the admin top bar that gathers every "needs attention" count (expired, expiring soon, low stock,
   follow-ups due) in one place, wherever the user is.

## Decisions

### Batches

1. **Opt-in per product.** `Product.TracksExpiry` (bool, default false). Equipment that never expires is untouched. The product
   form has a "Tracks expiry (lot numbers and expiry dates)" switch; for a new product it starts ticked when the type is
   Pharmacy and unticked otherwise, and the user can change it.
2. **The ledger stays the source of truth.** Stock on hand is still the sum of every movement of the product. For a tracked
   product every movement also points at a **batch** (`StockMovement.BatchId`); a batch's balance is the sum of its movements.
   Invariant: for a tracked product the batch balances add up to stock on hand. An untracked product's movements have no batch.
3. **A batch** belongs to one product and has a lot number (1 to 50 characters after trimming) and an expiry date (a calendar
   date, Philippine time). Lot numbers are unique per product, ignoring case and surrounding spaces. A batch is never deleted
   (it is history once it has movements); an empty batch simply stops being listed by default.
4. **Receiving stock** for a tracked product takes a lot number and an expiry date instead of a batch. A matching lot is topped
   up when the expiry date is the same; the same lot with a different expiry date is refused (400 on `expiryDate`: "Lot {lot}
   already expires on {date}."). A new lot creates the batch. The expiry date must be today or later and no more than 20 years
   ahead.
5. **Every other movement** of a tracked product (Sold by hand, Damaged, Expired, Adjustment, Returned) names a batch
   (`batchId`, required, 400 "Choose a batch." when missing, 400 "Batch not found for this product." when foreign). A batch's
   balance can never go below zero (400 on `quantityChange`: "Not enough stock in this batch. In batch: {n}."). Sending a
   batch or lot for an untracked product is refused (400 "This product does not track expiry.").
6. **Turning tracking on** for a product that already has stock creates one batch, lot `OPENING`, **no expiry date**, holding
   `stock on hand - sum of its batch balances` when that is above zero. The ledger stays append-only: two Adjustment
   movements of equal and opposite size (one without a batch, one in `OPENING`) move the stock, so stock on hand does not change. Any batch can be edited later (lot number and expiry
   date) to give it its real details. A batch with no expiry date never counts as expired or expiring and is sold last.
7. **Turning tracking off** is refused while any batch still has stock (409 "Move or write off the stock in its batches first.").
   When every batch is empty it is allowed; the batches stay as history and new movements have no batch. Turning it on again
   follows decision 6 (the formula handles it).
8. **Edit a batch** (`PUT`): lot number and expiry date only (same validation as receiving, except that the expiry date may
   be in the past, since stock may already have expired). Audited.

### Selling the soonest-expiring stock first (FEFO)

9. **Allocation.** Recording a sale takes each tracked line from the product's batches ordered by expiry date ascending, no
   expiry date last, then lot number. It writes one Sold movement per batch used. Untracked lines work as today.
10. **Expired stock is never sold.** A batch is expired from the day after its expiry date (still sellable on the expiry date
    itself), compared with today in Philippine time. Only unexpired batches with a balance take part. When they cannot cover
    the quantity the whole sale fails with 409 "Not enough unexpired stock for {product}. Available: {n}." (On hand may be
    higher; the message says what can actually be sold.)
11. **Sale line allocations.** A new table records which batches each sale line took from
    (`SaleLineAllocation`: `SaleLineId`, `BatchId`, `Quantity`).
12. **Voiding a sale** writes the Returned movements back to the same batches, using the allocations. A tracked line with no
    allocations (the sale was recorded before the product was tracked) returns to the product's `OPENING` batch, created
    (lot `OPENING`, no expiry date) if the product has none. An untracked line works as today.
13. **No UI change in the Mark as sold dialog.** It already shows an error when stock is short; the new message appears there.

### Expiry alerts

14. **Two settings** (System Settings, built-in, read by the code):
    - `expiry_alert_days`: "Batches expiring within this many days are flagged as expiring soon." Integer, default 90, 1 to 730.
    - `dashboard_expiry_list_size`: "How many expiring or expired batches the dashboard lists." Integer, default 10, 1 to 100.
15. **Definitions** (only batches with a balance above zero, and only for tracked products; "today" is the Philippine date):
    **expired** = expiry date before today; **expiring soon** = expiry date from today to today plus `expiry_alert_days`
    inclusive. A batch with no expiry date is neither.
16. **Dashboard** (`GET /api/admin/dashboard/summary` gains fields): `expiredBatches`, `expiredUnits`, `expiringSoonBatches`,
    `expiringSoonUnits`, and `expiryList`: the soonest-expiring expired or expiring-soon batches, at most
    `dashboard_expiry_list_size`, each `{ productId, productName, sku, batchId, lotNumber, expiryDate, quantity, daysLeft }`
    (`daysLeft` is negative for expired). The page shows two stat cards, **Expired** and **Expiring soon**, each with the
    batch count and the units as a hint, and a short list under them (expired rows first because they sort first). The product
    name links to the product for someone who holds `products`.
17. **Write off** on an expired row (shown only to someone who holds `products`): confirms, then posts an Expired movement for
    the batch's whole balance (the existing stock-movement endpoint, note "Written off: expired lot {lot}"). No new endpoint.
    If the balance changed meanwhile the server's "not enough stock in this batch" message is shown.
18. **Shop and stock counts are unchanged.** Stock on hand, low stock and the shop's availability still count every unit
    until expired stock is written off. This is deliberate (physical stock is physical stock); the dashboard flags it
    loudly until it is written off. Excluding expired stock from the shop is out of scope.

### Notification bell

19. **What it is:** an alerts summary derived live from the data, not an inbox. Nothing is stored; there is no read or unread
    state, no dismissing, no history. An alert disappears when its cause is fixed.
20. **Where:** a bell icon button at the right end of the admin top bar, on every screen size (next to the Menu button on
    phones). It carries a count badge (hidden at 0, "99+" above 99). Its accessible name is "Notifications" with the count
    ("Notifications, 7 alerts"); it is a disclosure button (`aria-expanded`).
21. **Panel:** opens under the bell (a full-width sheet under the top bar on phones). It lists one row per **non-empty** group,
    each a link with the count and a sentence: "3 batches expired", "5 batches expiring within 90 days",
    "4 products low on stock", "2 follow-ups due". With nothing to show: "You're all caught up." Escape or a click outside
    closes it and focus returns to the bell; following a link closes it.
22. **Groups and permissions.** The groups are filtered by what the user may open; no new permission, and the bell is hidden
    when none of the user's permissions apply:

    | Group | Needs | Counts | Links to |
    |---|---|---|---|
    | Expired | `products` | tracked batches with stock that are expired | `/admin/products?expiry=expired` |
    | Expiring soon | `products` | tracked batches with stock expiring within `expiry_alert_days` | `/admin/products?expiry=soon` |
    | Low stock | `products` | products with stock at or below their reorder level | `/admin/products?lowStock=1` |
    | Follow-ups due | `inquiries` | inquiries due today or overdue (existing definition) | `/admin/inquiries?followUp=due` |

23. **Endpoint:** `GET /api/notifications` (any signed-in user; deliberately not under `/api/admin`, whose routes each require exactly one module permission). Returns
    `{ expired, expiringSoon, lowStock, followUpsDue, expiryAlertDays }` with each group's count, or `null` for a group the
    caller's permissions do not cover (the page uses `null` to hide the group; 0 hides the row but keeps the bell).
24. **Freshness:** the bell refetches every 60 seconds, when the window regains focus, and after any change that can move a
    count (stock movement, sale or void, batch edit, product save, follow-up change, status change) by invalidating the
    `['admin', 'notifications']` query key.
25. **Products list filters** (so the links land somewhere useful): `GET /api/admin/products` gains `expiry` (`expired` or
    `soon`, anything else ignored) next to the existing low-stock filter. The Products page reads `?expiry=` and `?lowStock=1`
    once to open with them set, and shows an **Expiry** select (Any, Expired, Expiring soon) beside "Low stock only".
    A product matches when it has a qualifying batch (decision 15).

## API

All under the `products` permission unless stated. Names follow the existing stock endpoints.

| Method and path | Body | Result |
|---|---|---|
| `GET /api/admin/products/{id}/batches` | none | 200 `[{ id, lotNumber, expiryDate, quantity, status }]`, `status` is `Expired`, `ExpiringSoon` or `Ok` (no expiry date is `Ok`), ordered by expiry date ascending (none last). All batches, empty ones included (the page hides empty ones by default). 404 unknown product. |
| `PUT /api/admin/products/{id}/batches/{batchId}` | `{ lotNumber, expiryDate }` | 200 the batch. 404; 400 `lotNumber` (required, 50 characters, "Lot {lot} already exists for this product."), 400 `expiryDate` (required, "Date is invalid."). |
| `POST /api/admin/products/{id}/stock-movements` | existing body plus `batchId?`, `lotNumber?`, `expiryDate?` | As in decisions 4 and 5. The created movement gains `batchId` and `lotNumber`. |
| `GET /api/admin/products/{id}/stock-movements` | none | Each movement gains `batchId` and `lotNumber` (null when none). |
| `POST` and `PUT /api/admin/products` | existing body plus `tracksExpiry` | Decisions 6 and 7 apply. The admin product JSON gains `tracksExpiry`. |
| `GET /api/admin/products` | new `expiry=expired\|soon` | Decision 25. |
| `GET /api/notifications` | none | Decision 23. Any signed-in user, no module permission; groups are filtered by the caller's permissions. |
| `GET /api/admin/dashboard/summary` | none | Decision 16. |

The public catalogue API is unchanged.

## Data

- Table `StockBatches`: `Id`, `ProductId` (FK to `Products`, restrict delete), `LotNumber` (max 50), `ExpiryDate` (`date`, null),
  `CreatedAt` (`timestamptz`); unique index on (`ProductId`, lower(`LotNumber`)); index on `ExpiryDate`.
- Column `StockMovements.BatchId` (FK to `StockBatches`, restrict delete, null) with an index.
- Table `SaleLineAllocations`: `Id`, `SaleLineId` (FK to `SaleLines`, cascade), `BatchId` (FK, restrict), `Quantity`.
- Column `Products.TracksExpiry` (bool, default false).
- Two built-in settings (decision 14), inserted by the existing seeder.
- One migration, `AddStockBatches`. No data backfill: every existing product starts untracked, so nothing changes until
  someone turns tracking on.
- Demo data: a few pharmacy products become tracked, with batches that are expired, expiring soon and fine, so the dashboard,
  the bell and a sale can be tried straight away.

## Screens

- **Product form:** the Tracks expiry switch (decision 1). Turning it off with stock in batches shows the 409 message.
- **Stock panel (product page):**
  - For a tracked product, a **Batches** table above the history: Lot, Expiry (with an Expired or Expiring soon badge), On hand,
    and an Edit button (lot and expiry, inline). Empty batches are hidden behind a "Show empty batches" toggle.
  - The movement form for a tracked product: Received shows Lot number and Expiry date fields; every other reason shows a Batch
    select (lot, expiry, on hand; expired batches are listed too, since they are what gets written off).
  - The history gains a Lot column (blank for untracked).
- **Dashboard:** the two stat cards and the short list (decision 16), with Write off buttons.
- **Top bar:** the bell and its panel (decisions 20 to 22), in `AdminLayout`.
- **Products page:** the Expiry filter (decision 25).
- **System Config:** the two new settings appear in the existing settings table with their remarks; no screen change.

## Concurrency and audit

- Movements, sales and voids already lock the product row before reading the ledger; batch balances are read under the same
  lock, so two sales cannot both take the last units of a batch. Sale allocation locks products in ascending id order as
  today.
- Audit (area Stock, except the product flag which belongs to the existing product update entry): receiving a new lot adds
  the lot to the existing `stock.moved` summary; editing a batch records `batch.updated` with a before and after change set;
  turning tracking on or off appears in the product's change set and, for decision 6, notes the opening batch.

## Testing

- **API tests (real Postgres):** receive validations (new lot, top-up, expiry conflict, past date); batch required and
  balance floor; FEFO across several batches including a batch with no expiry date last; expired batch skipped and the
  "unexpired" message; expiry date itself still sellable and the next day not; void returning to the original batches and to
  `OPENING` for an old sale; turning tracking on (opening batch with the right balance, zero stock gives none) and off (refused
  with stock, allowed when empty); batch edit; dashboard counts and list at the `expiry_alert_days` boundaries and the list
  size cap; Products `expiry` filter; notifications endpoint per role (a Staff role without `products` sees `null` groups);
  setting range validation.
- **Frontend tests:** product form switch default by type; stock panel (batches table, receive fields, batch select, edit);
  dashboard stats, list and write-off confirm; bell (badge, 99+, panel rows by group, all caught up, hidden without
  permissions, Escape and outside click, focus return, links); Products page filters from the URL.
- **Docs:** README, `docs/architecture/backend.md` and `frontend.md`, and a new section in the manual test plan (batches,
  selling, alerts, bell) with a stable case id prefix.

## Out of scope (can follow)

Supplier and purchase orders; cost per batch (cost stays on the product); barcodes or scanning; reserving stock for open
inquiries; email, SMS or push notifications; read/unread state, dismissal or history for the bell; excluding expired stock
from the shop or low-stock counts; recalls by lot.
