# Suppliers and purchase orders: design

**Status:** awaiting review (2026-12-23). Roadmap phase 2.

## Problem

Stock arrives through **Received** on one product at a time, with no record of who it was bought from, what was ordered, what
is still on the way, or what it cost.

## Decisions

Answered by the user:

1. Orders first, then receiving (all or part of an order).
2. One new permission, `purchasing`, for suppliers, orders and receiving. Owner and Staff get it by default.
3. Receiving updates the product's cost price to the unit cost on the order (latest cost, not an average).

Made while writing this spec (change any of them at review):

4. Receiving creates the ordinary `Received` stock movements through the same logic as today, not a second stock path.
5. A unit cost of 0 (free goods) does not change the cost price.
6. A product appears at most once on an order.
7. No over-receiving. Extra units are recorded as a stock adjustment or on a new order.

## Data

| Entity | Fields | Notes |
|---|---|---|
| `Supplier` | name (required, unique ignoring case and outer spaces, ≤150), contact person (≤100), phone (≤30), email (≤254, valid if given), notes (≤1000), active | Never deleted, only deactivated |
| `PurchaseOrder` | number, supplier, status, expected date (optional), notes (≤1000), closed short (flag), created by/at, ordered at | Number is `PO-0001`, from a database sequence; gaps are allowed, numbers are never reused |
| `PurchaseOrderLine` | order, product, quantity (≥1), unit cost (same rules as a product's cost price), received quantity | 1 to 100 lines per order |
| `StockMovement` | new nullable column: purchase order line | Links a receipt to its order |

There is no separate receipt table: an order's receiving history is its linked stock movements.

## Order life

| Status | Allowed |
|---|---|
| Draft | edit everything, mark as ordered, cancel |
| Ordered | edit expected date and notes, receive, cancel |
| Partly received | edit expected date and notes, receive, close short |
| Received | nothing (closed short shows as "Received (short)") |
| Cancelled | nothing |

Lines and supplier are locked once ordered. An inactive supplier cannot be chosen for a draft, and a draft that has one cannot
be marked as ordered; orders already placed with it can still be received.

## Receiving

The person enters a quantity for any of the outstanding lines (at least one), at most what is outstanding. A product that
tracks expiry also needs a lot number and expiry date, validated exactly as in the stock panel. Whether it tracks expiry is
decided at the time of receiving, not of ordering. One receipt takes one lot per line; a line arriving in two lots is received
twice.

One receipt is one transaction: all lines or none. It locks the order, then the products in id order (the order sales use), so
two people receiving at once cannot over-receive. For each line it adds the stock movement (note: the order number), adds to
the received quantity, and sets the cost price (decision 3 and 5). The order becomes Partly received or Received.

`RecordStockMovement` is split so its validation and ledger write can run inside a caller's transaction; its behaviour and API
do not change.

## API

All under `/api/admin`, permission `purchasing`.

- `GET/POST /suppliers`, `PUT /suppliers/{id}` (includes active)
- `GET /purchase-orders` (paged, filter by status, search by number or supplier), `GET /purchase-orders/{id}`
- `POST /purchase-orders`, `PUT /purchase-orders/{id}`
- `POST /purchase-orders/{id}/order`, `/cancel`, `/close`, `/receipts`

A status change that no longer fits (someone else got there first) is a 409 with a sentence saying why. Field errors are 400
and keyed by line (`lines[0].quantity`), as in sales.

The product picker needs products, and a custom role may hold `purchasing` without `products`, so
`GET /purchase-orders/product-options` returns id, name, SKU, cost price and whether it tracks expiry.

## Permission and audit

`purchasing` is added to the registry after Products. A migration grants it to Owner and Staff once; SuperAdmin has it in code;
custom roles start without it. Every write is audited (area **Purchasing**): supplier added or changed, order created, edited,
ordered, cancelled, closed short and received, plus the stock and cost price changes a receipt makes.

## Screens

A new front-end slice, `purchasing`, with a **Purchasing** menu item and two tabs.

- **Orders:** list with status filter and search; "New order" page (supplier, expected date, notes, lines with a running
  total); order page with actions by status, a **Receive** dialog prefilled with the outstanding quantities, and the receiving
  history.
- **Suppliers:** list, add and edit in a dialog, active toggle.
- **Product page:** "On order: n" (outstanding units on Ordered and Partly received orders), sent with the admin product so the
  `products` slice does not import `purchasing`.

Both screens work on a phone, like the existing lists. Results of actions use toasts; form errors stay inline.

## Testing

- API tests on real Postgres: each status rule, receiving (partial, full, tracked and untracked, cost update, zero cost,
  over-receive, all-or-nothing, two concurrent receipts), supplier rules, permissions, audit entries, migration grants.
- Front-end tests for each screen and state, then a desktop and phone check in the browser.
- New cases in the manual test plan, and two demo suppliers and one open order in the demo data.

## Out of scope

Undoing a receipt (use a stock adjustment), returns to suppliers, payments and balances, supplier performance, printing or
emailing an order, creating an order from a low-stock alert, a notification for late orders.
