# Walk-in sales: design

Date: 2026-12-23. Status: decisions confirmed by the owner.

## Goal

Record a sale that did not start as an inquiry in the app (counter, phone, chat), so stock, revenue, profit and the audit
log include it. Extends `2026-12-14-sales-design.md`, replacing its "no walk-in sales" decision and "no sales list" scope.

## Decisions

| # | Decision |
|---|----------|
| 1 | Each sale records its source: `WalkIn`, `Phone`, `Chat`, `Other`, or `Inquiry` (set by the server for a sale from an inquiry; never accepted from the client). New sales default to Walk-in. Existing sales become `Inquiry`. |
| 2 | New permission `record_sales`, label "Record sales", description "Record sales that did not come from an inquiry and see the sales list.", listed before `sales`. The migration grants it once to Owner and Staff. |
| 3 | New admin page **Sales** (top-level menu item after Inquiries), needing `record_sales`: list, sale details, **New sale**. |
| 4 | Voiding, profit and revenue totals stay with `sales`. A user **without** `sales` sees only today's sales (Philippine day), in the list and by id; older ones are a 404. |
| 5 | Customer name is optional (up to the inquiry's customer-name limit). No phone, no payment method, no receipt, no back-dating. |
| 6 | Unit price is prefilled from the product and may be edited, as for inquiry sales. Cost is never sent to these screens. |
| 7 | A resend must not sell twice: the client creates the sale id. |

## Data

`Sale.InquiryId` becomes nullable. New `Sale.Source` (stored as a string, like the other enums; existing rows `Inquiry`) and
`Sale.CustomerName` (nullable). The partial unique index on `InquiryId` stays. A sale without an inquiry writes ledger notes
`Sale {first 8 of sale id}` and `Void of sale {first 8}`; inquiry sales keep theirs.

## API (under `/api/admin`)

- `POST /sales` (`record_sales`): `{ id, source, customerName?, lines: [{ productId, quantity, unitPrice }] }`, 201 with the
  sale. `id` is a non-empty GUID; if a sale with that id already exists, respond 200 with it and change nothing (also when
  two requests race). 1 to 100 lines, a product once, quantity 1 to 999, unit price as for inquiry sales. Errors keyed `id`,
  `source`, `customerName`, `lines`, `lines[i].productId|quantity|unitPrice`. Unknown product is a `lines[i].productId` error.
  Stock shortage is a 409 with the same sentences as inquiry sales. Unpublished products can be sold. Locks: products in
  ascending id order; expiry-tracked products take unexpired batches as inquiry sales do. One transaction; shared stock
  logic with `RecordSale`, not a copy. Audit (area Sales, `sale.recorded`): "Recorded a walk-in|phone|chat sale of ₱x", plus
  " to {name}" when given ("other" source: "Recorded a sale of ₱x").
- `GET /sales?period=today|7d|month|all&source=&search=&page=&pageSize=` (`record_sales`): paged, newest first, default period
  `today`, default page size 20. Without `sales` the period is always today. Search matches the customer name. Includes
  inquiry sales and voided ones. Item: `id, source, status, customerName, inquiryId, total, units, soldAt, soldBy`.
- `GET /sales/{id}` (`record_sales`): the sale DTO.
- `GET /sales/product-options?search=` (`record_sales`): up to 20 by name (name or SKU):
  `id, name, sku, price, available` (units that can be sold now; unexpired only for tracked products).
- The sale DTO gains `source` and `customerName` (the inquiry's customer name for an inquiry sale); `inquiryId` is nullable.
- `POST /sales/{id}/void` and `GET /sales/summary` keep needing `sales`. Void works for a sale without an inquiry.

## Screens

- `/admin/sales`: source chips or select, customer search, period chips (only with `sales`; otherwise a line "Showing today's
  sales."), table on wide screens and cards on phones: time, customer ("Walk-in customer" when blank), source, total, sold
  by, Voided badge. No period totals.
- `/admin/sales/new`: source (default Walk-in), customer name, product search, one row per product (quantity, unit price,
  line total, a warning when quantity exceeds available, remove), order total, **Record sale**. The id is created once per
  form, so pressing again after a network error cannot sell twice. Errors map onto rows; a 409 shows the server sentence.
  On success: toast "Sale recorded." and open the sale.
- `/admin/sales/:id`: lines, total, source, customer, who and when, link to the inquiry for an inquiry sale (only for
  `inquiries` holders), **Void sale** (with `sales`), **New sale**.
- 375px without sideways scroll, 44px targets, focus kept sensible, toasts through `notify`.
- After recording or voiding, invalidate the admin queries so dashboard, products and lists are current.

## Docs and tests

README, architecture docs, manual test cases. API tests on PostgreSQL: permissions, record then void with stock checked,
duplicate id, two sales of the last unit, today-only visibility, migration default for existing rows. Front-end tests for the
three screens, menu and permission.

## Out of scope

Receipts, discounts as a concept, senior/PWD handling, payment method, editing a sale, export, barcode entry.
