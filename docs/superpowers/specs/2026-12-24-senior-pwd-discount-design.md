# Senior/PWD discount and sales slip: design

Date: 2026-12-24. Status: awaiting review. Roadmap phase 3.

## Goal

Give the statutory senior citizen and PWD discount at the counter, keep a record of who claimed it, and print a slip for the
customer. Extends `2026-12-23-walk-in-sales-design.md`, replacing its "no receipt, no senior/PWD handling" scope.

## Decisions

| # | Decision |
|---|----------|
| 1 | The discount is stored on the sale: the VAT removed and the 20% taken off per line, and the claimant on the sale. The unit price stays the shelf price. |
| 2 | Each product has a **Senior/PWD discount** yes/no. Existing and new Medicine products start on, equipment off. |
| 3 | Whether the store is VAT-registered is a System Config setting with no default answer. **The discount is off until it is set.** |
| 4 | Available on every sale: **New sale** and **Mark as sold**. |
| 5 | The printed slip is **not** an official receipt and says so. The store keeps issuing BIR invoices as it does now. |
| 6 | One discount per sale (senior or PWD, never both). |

## The sum

Per eligible line, with `gross = quantity x unit price`, each step rounded to centavos, halves away from zero:

| | VAT-registered | Not VAT-registered |
|---|---|---|
| Base | `gross / 1.12` | `gross` |
| VAT removed | `gross - base` | 0 |
| Discount | `base x 20%` | `base x 20%` |
| To pay | `base - discount` | `base - discount` |

A ₱112 medicine is ₱80.00 (VAT-registered) or ₱89.60 (not). Lines that are not eligible are charged in full.

The server does the sum; the screens show the same sum as a preview. Stored amounts never change when a product, a price or
a setting changes later.

## Data

- `Product.SeniorPwdDiscount` (bool). Migration: true where the type is `Pharmacy`, else false.
- `Sale.DiscountType` (null, `Senior`, `Pwd`; stored as a string), `Sale.DiscountName`, `Sale.DiscountIdNumber`,
  `Sale.InvoiceNumber` (nullable). The three discount columns are all null or all set (check constraint).
- `SaleLine.VatRemoved`, `SaleLine.DiscountAmount` (numeric(18,2), default 0). A line's net is
  `quantity x unitPrice - vatRemoved - discountAmount`. Existing rows keep 0.

## Settings

A new setting kind `Text` (may be empty, up to 200 characters).

| Name | Kind | Default | Remarks shown in System Config |
|---|---|---|---|
| `store_vat_registered` | Integer 0 to 2 | 0 | 0 = not answered (senior/PWD discount is off), 1 = VAT-registered, 2 = not VAT-registered. |
| `store_name` | Text | empty | Printed on the sales slip. |
| `store_address` | Text | empty | Printed on the sales slip. |
| `store_tin` | Text | empty | Printed on the sales slip. |

## API (under `/api/admin`)

- `POST /sales` and `POST /inquiries/{id}/sale` accept two optional fields: `discount: { type, name, idNumber }` and
  `invoiceNumber` (up to 40 characters).
  - `type` is `Senior` or `Pwd`; `name` (up to 120) and `idNumber` (up to 40) are required with it. Errors keyed
    `discount.type`, `discount.name`, `discount.idNumber`, `invoiceNumber`.
  - A discount while the VAT setting is 0 is a `discount.type` error: "Set whether the store is VAT-registered in System
    Config first."
  - A discount when no line sold is eligible is a `discount.type` error: "None of these products gets the discount."
- `GET /sales/store-info` (`record_sales`, and whoever can record from an inquiry):
  `{ storeName, storeAddress, storeTin, vatRegistered: true | false | null }`.
- `GET /sales/product-options` and the inquiry sale draft gain `discountEligible` per product.
- The sale DTO gains `discountType`, `discountName`, `discountIdNumber`, `invoiceNumber`, `vatRemoved`, `discountAmount`;
  each line gains `vatRemoved`, `discountAmount`; `lineTotal` and `total` are the net.
- `GET /sales` gains `discount=senior|pwd|any` and each item `discountType`. The ID number is not in the list and is not
  searchable.
- Revenue and profit (`GET /sales/summary`, the dashboard, sorting and totals in the list) use the net.
- Product create, edit and read carry `seniorPwdDiscount`; a change shows in the audit log like other product fields. The
  public catalog does not expose it.
- Audit for a discounted sale adds "with senior citizen discount" or "with PWD discount" to the summary. **The ID number
  never goes into the audit log.**

Permissions do not change. A user without `sales` still sees only today's sales, so only today's ID numbers.

## Screens

- **Product form:** a **Senior/PWD discount** checkbox. It starts ticked for a new Medicine and unticked for equipment;
  changing the type changes it for a new product only, as **Tracks expiry** does.
- **New sale** and **Mark as sold:**
  - **Discount** select: None (default), Senior citizen, PWD. When the VAT setting is unanswered it is disabled, with the
    sentence above under it.
  - Choosing one shows **Name on ID** (prefilled from the customer name) and **ID number**.
  - Each eligible line shows VAT removed, discount and amount; others say "No discount". The total shows gross, VAT
    removed, discount and to pay.
  - If an eligible line's price is below the product's current price: "This price is already marked down. Give the larger of
    the two discounts, not both." It warns; it does not block.
  - **BIR invoice no.** (optional).
- **Sale details** (the page, and the panel on an inquiry row): the discount figures, claimant, ID number and invoice number,
  and a **Print slip** button.
- **Sales list:** a **Discount** filter; a "Senior" or "PWD" badge on the row.
- **Slip:** prints only the slip (no menu or buttons), readable on A4 and on an 80 mm receipt printer: store name, address,
  TIN; date and time; sale number (first 8 of the id); who sold; customer; lines; gross, VAT removed, discount, total;
  for a discount the type, name, ID number and a signature line; "BIR invoice no." (the number, or a blank line); and
  **"This is not an official receipt."** A voided sale's slip says **VOIDED**. Blank store fields are left out.

## Docs and tests

README, architecture docs, manual test cases. API tests on PostgreSQL: the sum in both VAT states with rounding cases,
mixed eligible and ineligible lines, each validation error, the setting unanswered, resend of a discounted sale, revenue
and profit, the migration default, the ID number absent from the audit log and the list. Front-end tests for the product
checkbox, both sale forms, details, list filter and slip.

## Limits and out of scope

The app does not check prescriptions, the ID itself, or that the goods are for the claimant's own use; staff do.
Not included: official BIR invoices, daily report, CSV/PDF export, other discounts or promos, purchase-quantity booklets,
adding a discount to a sale already recorded (void and record again).

**Confirm with an accountant before use:** the sum above and which products are ticked. The rules (RA 9994, RA 10754) were
taken mostly from summaries, not BIR's own text.
