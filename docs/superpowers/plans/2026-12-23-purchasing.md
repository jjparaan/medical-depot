# Purchasing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development.

**Goal:** Suppliers, purchase orders and receiving into stock.

**Architecture:** New `Purchasing` domain and application folders; receipts write ordinary stock movements through logic shared
with `RecordStockMovement`. A new front-end slice `purchasing`.

**Tech Stack:** ASP.NET Core .NET 10, EF Core + PostgreSQL; React 19 + TypeScript + Vite, TanStack Query, Sonner.

**Spec:** `docs/superpowers/specs/2026-12-23-purchasing-design.md` (binding; read it first).

**Note on form:** this plan fixes names, shapes, rules and required tests. Method bodies follow the patterns of the named
existing files; it does not repeat them.

## Global Constraints

- Permission key `purchasing`, label "Purchasing", description "Suppliers, purchase orders and receiving stock.", listed after Products. Grantable to any stored role; a migration grants it to Owner and Staff once.
- All routes under `/api/admin`, each group `.RequirePermission(Permissions.Purchasing)`.
- Every write is audited with area `AuditAreas.Purchasing` (`"Purchasing"`, added to `AuditAreas.All` after `Stock`), in the same `SaveChanges` as the change. Audit guard tests must pass.
- Field errors are 400, keyed like `lines[0].quantity`; state conflicts are 409 with a full sentence.
- Clean Architecture and front-end slice rules are enforced by tests and lint; keep them.
- Front end: results of actions use `notify` from `@/shared/lib/notify`; form errors stay inline; screens work at 375px with no sideways scroll; touch targets at least 44px.
- TDD: write the failing tests first. API tests run on real Postgres, one database per test class. Stop nothing you did not start.
- Commit on `feature/purchasing` at the end of each task, trailer `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. Never push or merge.
- No servers should be running during `dotnet build`/`dotnet test` (the controller stops them).

## Shared names (all tasks)

```
enum PurchaseOrderStatus { Draft = 1, Ordered = 2, PartlyReceived = 3, Received = 4, Cancelled = 5 }   // JSON as strings
Supplier { Guid Id; string Name; string NameKey; string? ContactPerson; string? Phone; string? Email; string? Notes; bool IsActive = true; DateTimeOffset CreatedAt }
PurchaseOrder { Guid Id; int Sequence; Guid SupplierId; Supplier? Supplier; PurchaseOrderStatus Status; DateOnly? ExpectedOn; string? Notes;
                bool ClosedShort; string CreatedBy; DateTimeOffset CreatedAt; DateTimeOffset? OrderedAt; List<PurchaseOrderLine> Lines }
PurchaseOrderLine { Guid Id; Guid PurchaseOrderId; Guid ProductId; Product? Product; int Quantity; decimal UnitCost; int ReceivedQuantity; int Position }
StockMovement.PurchaseOrderLineId : Guid?
Number text: "PO-" + Sequence.ToString("0000")   // Sequence from a Postgres sequence
```

## API shapes

```
SupplierDto(Id, Name, ContactPerson, Phone, Email, Notes, IsActive)
SupplierRequest(Name, ContactPerson, Phone, Email, Notes, IsActive)
GET  /api/admin/suppliers                      -> SupplierDto[] ordered by name (all, including inactive)
POST /api/admin/suppliers                      -> SupplierDto (201)
PUT  /api/admin/suppliers/{id}                 -> SupplierDto

PurchaseOrderRequest(Guid SupplierId, DateOnly? ExpectedOn, string? Notes, Lines: [{ Guid ProductId, int Quantity, decimal UnitCost }])
PurchaseOrderSummaryDto(Id, Number, SupplierName, Status, ClosedShort, ExpectedOn, Total, OrderedUnits, ReceivedUnits, CreatedAt)
PurchaseOrderDto(Id, Number, SupplierId, SupplierName, Status, ClosedShort, ExpectedOn, Notes, Total, CreatedBy, CreatedAt, OrderedAt,
                 Lines: [{ Id, ProductId, ProductName, Sku, TracksExpiry, Quantity, UnitCost, ReceivedQuantity }],
                 Receipts: [{ Id, ProductName, Quantity, LotNumber, CreatedBy, CreatedAt }])   // newest first
GET  /api/admin/purchase-orders?status=&search=&page=&pageSize=   -> PagedResult<PurchaseOrderSummaryDto>, newest first, pageSize default 20
GET  /api/admin/purchase-orders/{id}           -> PurchaseOrderDto
GET  /api/admin/purchase-orders/product-options?search=   -> [{ Id, Name, Sku, CostPrice, TracksExpiry }], by name, at most 20
POST /api/admin/purchase-orders                -> PurchaseOrderDto (201, Draft)
PUT  /api/admin/purchase-orders/{id}           -> PurchaseOrderDto
POST /api/admin/purchase-orders/{id}/order | /cancel | /close   (no body) -> PurchaseOrderDto
POST /api/admin/purchase-orders/{id}/receipts  { lines: [{ lineId, quantity, lotNumber?, expiryDate? }] } -> PurchaseOrderDto
```

---

### Task 1: Data model, permission and suppliers API

**Files:** `Domain/Purchasing/{Supplier,PurchaseOrder,PurchaseOrderLine,PurchaseOrderStatus}.cs`; `Domain/Inventory/StockMovement.cs`; `Domain/Auth/Permissions.cs`; `Domain/Audit/AuditEntry.cs`; `IAppDbContext`, `AppDbContext`, one migration `AddPurchasing` (tables, sequence, nullable movement column, Owner and Staff grants — follow how `AddSales` granted its permission); `Application/Purchasing/{SupplierDtos,ListSuppliers,CreateSupplier,UpdateSupplier}.cs`; DI; `Api/Endpoints/PurchasingEndpoints.cs`; tests `tests/MedicalDepot.Api.Tests/SupplierTests.cs`.

**Rules:** name required, trimmed, ≤150, unique on `NameKey` (trimmed, upper-cased; unique index; duplicate → 400 `name` "A supplier with this name already exists."); contact ≤100; phone ≤30; email ≤254 and a valid address when given; notes ≤1000; blanks stored as null. No delete.

**Tests required:** create/list/update round trip; each validation message; duplicate name ignoring case and spaces on create and on rename; deactivate and reactivate; 401 anonymous, 403 Investor and a role without `purchasing`, 200 Staff and Owner; audit entries for create and update (update lists changed fields); existing permission/role-matrix tests updated for the new module.

### Task 2: Purchase orders API (no receiving)

**Files:** `Application/Purchasing/{PurchaseOrderDtos,ListPurchaseOrders,GetPurchaseOrder,SavePurchaseOrder,ChangePurchaseOrderStatus,ListProductOptions}.cs`; endpoints; tests `PurchaseOrderTests.cs`.

**Rules:** supplier must exist and be active (400 `supplierId`); 1–100 lines (400 `lines`); product exists and appears once (`lines[i].productId`); quantity 1..1,000,000; unit cost validated exactly as a product's cost price is in `ProductRules` (`lines[i].unitCost`); notes ≤1000. PUT on a Draft replaces everything; on Ordered or PartlyReceived only `ExpectedOn` and `Notes` change and the request's supplier and lines are ignored; on Received or Cancelled 409. `order`: Draft only, supplier must be active (409), sets OrderedAt. `cancel`: Draft or Ordered. `close`: PartlyReceived only, sets ClosedShort and Received. Any other transition 409 with a sentence naming the current state. Status changes lock the order row (add `LockPurchaseOrderAsync` like `LockInquiryAsync`) inside a transaction. Search matches supplier name, or the number (`PO-0007` or `7`). Total = sum of quantity × unit cost.

**Tests required:** create, edit draft, every allowed and refused transition, edits after ordering keep lines, inactive supplier cases, each validation, list filter/search/paging, product options (works for a role with `purchasing` only), permissions, audit entries.

### Task 3: Receiving stock

**Files:** `Application/Inventory/RecordStockMovement.cs` (extract validation + ledger/batch write into an internal helper usable inside a caller's transaction; behaviour and existing tests unchanged); `Application/Purchasing/ReceivePurchaseOrder.cs`; endpoint; `Application/Catalog/AdminProductDto.cs` (add `OnOrder` last: outstanding units on Ordered and PartlyReceived orders); `Infrastructure/Seeding/DemoDataSeeder.cs` (two suppliers, one Ordered order, demo data only); tests `PurchaseReceivingTests.cs`.

**Rules:** order must be Ordered or PartlyReceived (409). Lines: at least one (400 `lines`), each `lineId` on this order and listed once, quantity 1..outstanding (`lines[i].quantity`, message "At most {n} still to receive."). Lot and expiry rules and messages are those of a `Received` movement, keyed `lines[i].lotNumber` / `lines[i].expiryDate`; an untracked product given a lot or expiry is refused. One transaction: lock order, then products in ascending id order; any error rolls back all. Per line: movement (reason Received, note = order number, PurchaseOrderLineId), ReceivedQuantity += q, and if UnitCost > 0 and differs, product CostPrice = UnitCost (and UpdatedAt). Status → Received when nothing is outstanding, else PartlyReceived. Audit: one Purchasing entry for the receipt listing each line, including cost price changes; the stock movements are audited as they are for a manual movement.

**Tests required:** partial then full; over-receive; tracked product new lot, existing lot, mismatched expiry, missing lot; untracked with lot; all-or-nothing when the second line is bad; cost updated / unchanged at zero cost; two concurrent receipts of the full quantity → exactly one succeeds; `OnOrder` through draft, ordered, partly received, closed; close after partial; receipts appear in the order's history; audit entries; permissions.

### Task 4: Suppliers and orders screens

**Files:** `frontend/src/features/purchasing/{types.ts,api.ts,index.ts,SuppliersPage.tsx,SupplierModal.tsx,OrdersPage.tsx,OrderFormPage.tsx,ProductPicker.tsx}` + tests; `eslint.config.js` (`purchasing: ['auth']`); `app/App.tsx` routes `/admin/purchasing` (orders), `/admin/purchasing/suppliers`, `/admin/purchasing/orders/new`, `/admin/purchasing/orders/:id/edit` behind `ProtectedRoute permission="purchasing"`; admin layout nav "Purchasing" after Products; `PermissionKey`; test helpers in `shared/test/auth.ts` (Owner and Staff get `purchasing`); Audit log area filter if it is listed in the front end.

**Behaviour:** tabs Orders / Suppliers. Orders list: status chips (All, Draft, Ordered, Partly received, Received, Cancelled), search, pagination, rows show number, supplier, status badge ("Received (short)" when closedShort), expected date, total; "New order" button. Order form: supplier select (active only), expected date, notes, lines added with the product picker (search box; unit cost prefilled with the product's cost price; a product already on the order cannot be added again), quantity, unit cost, line totals and order total, remove line; save creates or updates the draft and goes to the order page `/admin/purchasing/orders/:id` (built in Task 5; route it to a placeholder here). Suppliers: table, "Add supplier", edit dialog with active checkbox, Inactive badge. Follow `ProductsPage`, `UsersPage`, `AddUserModal` for structure and states (loading, error, empty).

**Tests required:** every state of both pages, filters in the request, form validation and server errors on their lines, permission gating of nav and routes.

### Task 5: Order page, receiving, product page, docs

**Files:** `features/purchasing/{OrderPage.tsx,ReceiveModal.tsx}` + tests; `app/App.tsx`; `features/products` (type `onOrder`, show "On order: n" in `StockPanel` next to On hand when above 0); test fixtures; `README.md`, `docs/architecture/{backend,frontend}.md`, `docs/testing/phase1-manual-test-plan.md`.

**Behaviour:** header with number, supplier, status, expected date, notes, total; lines with ordered / received / outstanding; receiving history. Actions by status: Draft — Edit, Mark as ordered, Cancel order; Ordered — Receive, Edit details, Cancel order; Partly received — Receive, Edit details, Close short; Received and Cancelled — none. Cancel and Close short ask for confirmation in a `Modal`. Edit details (expected date, notes) for placed orders. Receive dialog: one row per outstanding line prefilled with the outstanding quantity (0 means skip that line), lot number and expiry date for tracked products, errors mapped back to the right row even when rows were skipped; a 409 shows the server sentence and refreshes. After any change invalidate `['admin']`. Toasts: "Order marked as ordered.", "Order cancelled.", "Order closed short.", "Stock received.", "Order saved.", "Supplier saved." (the last two in Task 4).

**Tests required:** actions per status, confirmations, receive payload (skipped lines omitted), error mapping, conflict, "On order" shown and hidden.
