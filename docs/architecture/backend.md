# Back-end architecture

The API (`backend/`) follows Clean Architecture: four projects, with every dependency pointing inward.

```
                ┌──────────────────────────┐
                │      MedicalDepot.Api     │  web host: Program.cs, endpoints, HTTP helpers
                └──────┬──────────────┬─────┘
                       │              │ (Program.cs / Composition only: DI wiring)
                       ▼              ▼
┌──────────────────────────┐   ┌──────────────────────────────┐
│ MedicalDepot.Application │◄──┤  MedicalDepot.Infrastructure  │  EF Core + PostgreSQL, Identity, JWT,
│  use cases + ports       │   │  implements the ports          │  caches, seeders, migrations
└──────────┬───────────────┘   └──────────────┬───────────────┘
           │                                   │
           ▼                                   ▼
        ┌─────────────────────────────────────────┐
        │            MedicalDepot.Domain           │  entities and value rules, no dependencies
        └─────────────────────────────────────────┘
```

| Project | References | Packages |
| --- | --- | --- |
| `MedicalDepot.Domain` | nothing | none |
| `MedicalDepot.Application` | Domain | `Microsoft.EntityFrameworkCore` (no provider), DI and logging abstractions |
| `MedicalDepot.Infrastructure` | Application, Domain | Npgsql EF Core provider, `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.IdentityModel.JsonWebTokens`, `Microsoft.Extensions.*` (hosting, options, configuration binder) |
| `MedicalDepot.Api` | Application, Domain, Infrastructure (for composition only) | JWT bearer authentication, `Microsoft.EntityFrameworkCore.Design` (for `dotnet ef`) |

All package versions are pinned exactly, as before.

## What lives where

### Domain (`backend/src/MedicalDepot.Domain`)

Plain C# with no package or project references.

- `Catalog/`: `Category`, `Product` (with `PhotoUpdatedAt`), `ProductPhoto` (the bytes and content type, apart from the product so lists never load them), `ProductType`
- `Inventory/`: `StockMovement` (with a nullable `BatchId`), `StockReason`, `StockBatch` (a lot of one product: lot number, `LotKey`, expiry date; `OpeningLot` is the lot `OPENING`) (the stock ledger; stock on hand is the sum of the movements, and for a product that tracks expiry the batches add up to it)
- `Inquiries/`: `Inquiry` (with `FollowUpOn`, a `DateOnly?`, and its `Notes`), `InquiryItem`, `InquiryNote`, `InquiryStatus`
- `Sales/`: `Sale`, `SaleLine`, `SaleLineAllocation` (which batches a sale line took from), `SaleStatus`, `SaleSource` (a sale from an inquiry or, with a null `InquiryId`, without one; the lines freeze unit price and unit cost, and for a senior/PWD discount the VAT removed and the discount), `SeniorPwdDiscount` (the sum), `PaymentMethod` (`Cash`, `GCash`, `Maya`, `Card`, `BankTransfer`, `Other`), `CashCount` (one day's count; counted, expected and difference are computed properties)
- `Purchasing/`: `Supplier` (with `NameKey`, unique), `PurchaseOrder` (with `Sequence` from a database sequence, `ClosedShort`), `PurchaseOrderLine` (`Quantity`, `UnitCost`, `ReceivedQuantity`, `Position`), `PurchaseOrderStatus`; `StockMovement.PurchaseOrderLineId` (nullable) links a receipt to its line, so there is no receipt table
- `Settings/`: `SystemSetting`, and `SettingDefinitions` (the built-in settings registry: name, default, type, range, remarks, plus `SettingDefinition.TryNormalize`, which checks a value against its definition; `SettingKind` is `Integer`, `Decimal`, `Text` (may be empty, up to 200 characters) or `IntegerList`, the last a comma-separated list of whole numbers such as `report_range_days`, normalised to sorted, distinct values)
- `Auth/`: `Roles` (`BuiltIn`, the four built-in role names, and `IsBuiltIn`), `Permissions` (the module registry: key, label, description, `SuperAdminOnly`, `OwnerOrAbove`, and `IsGrantable(key, role)`, which says whether a stored grant counts: never for a SuperAdmin-only module, and for Users only to the Owner role), `RolePermission` (one stored grant)
- `Audit/`: `AuditEntry` (one line of the audit log: `At`, actor id and name, `Area`, `Action`, `Summary`, target type, id and label, `Changes`, and for sign-ins `Username` and `IpAddress`), `AuditChange` (`Field`, `Before`, `After`) and `AuditAreas` (`Sales`, `Stock`, `Purchasing`, `Products`, `Users`, `Roles`, `Settings`, `Inquiries`, `SignIn`, in that order, as `AuditAreas.All`)
- `Common/`: `Slugger`

`AppUser` is deliberately not here: it derives from Identity's `IdentityUser`, so it lives in Infrastructure.

### Application (`backend/src/MedicalDepot.Application`)

The use cases: one plain class per operation, with an `ExecuteAsync` method (no MediatR or other library). A use case takes
plain request records, holds every business rule, validation and orchestration step, and returns a `Result<T>`. It never
sees `IResult`, `HttpContext` or any other ASP.NET Core type.

| Folder | Use cases |
| --- | --- |
| `Auth/` | `Login` (records every sign-in outcome), `GetMe` |
| `Catalog/` | public: `ListPublicCategories`, `ListPublicProducts`, `GetPublicProduct`; admin: `ListCategories`, `CreateCategory`, `ListProducts`, `GetProduct`, `CreateProduct`, `UpdateProduct` (shared rules in `ProductRules`), `SetProductPhoto`, `RemoveProductPhoto`; public `GetProductPhoto` (helpers: `PhotoFormat`, `PhotoAddress`) |
| `Inventory/` | `ListStockMovements`, `RecordStockMovement`, `ListBatches`, `UpdateBatch` (shared ledger rules in `StockLedger`; `StockMovementWriter` validates and writes one movement for both a manual movement and a receipt; `ExpiryRules` defines expired and expiring soon; `BatchAllocator` and `BatchPool` pick the batches a sale takes from) |
| `Purchasing/` | `ListSuppliers`, `CreateSupplier`, `UpdateSupplier`, `ListPurchaseOrders`, `GetPurchaseOrder`, `ListProductOptions`, `SavePurchaseOrder`, `ChangePurchaseOrderStatus`, `ReceivePurchaseOrder` |
| `Inquiries/` | `SubmitInquiry`, `ListInquiries`, `ListInquiryCustomers`, `UpdateInquiryStatus`, `UpdateInquiriesStatus`, `AddInquiryNote`, `SetInquiryFollowUp`, `GetFollowUpCount` (helper: `InquiryQueries`, with `WithItemsAndSale`, `NotesFor` and `DueOn`) |
| `Sales/` | `GetStoreInfo`, `SaleDiscount` (checks the claim; `SaleWriter` computes the amounts from what it reads under the product locks), `GetSaleDraft`, `RecordSale`, `RecordWalkInSale`, `ListSales`, `GetSale`, `ListSaleProductOptions`, `VoidSale`, `ChangeSalePayment`, `GetTodaysCashCount`, `SaveCashCount`, `ListCashCounts`, `GetSalesSummary` (helpers: `SalePayment`, `CashLedger`, `SaleWriter`, what every recorded sale shares, `SaleQueries`, `SaleSources`, `SalesPeriodRules`, the dashboard periods, and `SaleNotes`, the ledger notes) |
| `Dashboard/` | `GetDashboardSummary` (stock, inquiry and expiry figures) |
| `Notifications/` | `GetNotifications` (the bell's list, one item per problem, with the caller's read state), `MarkNotificationsRead`, `MarkAllNotificationsRead` (helper: `NotificationFeed`) |
| `Users/` | `ListUsers`, `CreateUser`, `UpdateUser`, `ResetUserPassword`, `UnlockUser`, `GetAssignableRoles` (shared rules in `UserPolicy`) |
| `Settings/` | `ListSettings`, `CreateSetting`, `UpdateSettings` (shared rules in `SettingRules`) |
| `Rbac/` | `GetRoleMatrix`, `UpdateRoleMatrix`, `CreateRole`, `DeleteRole` (shared rules in `RoleNameRules` and `RoleMessages`) |
| `Audit/` | `ListAuditEntries`, `GetAuditFilters` (helpers: `AuditLog`, the `IAuditLog` implementation, `ChangeSet`, `AuditText` and `AuditLogExtensions.TryRecordAndSaveAsync`) |
| `Reports/` | `GetReportOptions`, `GetTopInquired`, `GetDemandVsStock`, `GetInquiryVolume`, `GetOpenInquiries`, `GetDailySales`, `GetSalesDay` (helpers: `ReportRange`, the period a report covers, and `PhilippineTime`, the UTC+08:00 dates and Monday weeks) |

`UserPolicy` holds who may manage whom. `UserPolicy.WithinAccess(caller, role, permissions)` is true for a SuperAdmin and otherwise
only when every module the role holds is a module the caller holds. `UserPolicy.AssignableRoles` (Staff, Investor, then each
custom role within the caller's access) feeds `GetAssignableRoles` (`GET /api/admin/users/roles`) and is enforced by
`CreateUser` and `UpdateUser`; `CanManage` applies the same limit to accounts on a custom role ("That account has more
access than you."), so a caller cannot hand out or take over more access than their own. Only the Owner and SuperAdmin hold the Users module (`OwnerOrAbove`), so they are the only callers; the limit matters for the Owner only if the SuperAdmin removes a module from the Owner.

The request and response records (the JSON contract) sit next to the use case that uses them, e.g. `ProductRequest` and
`AdminProductDto` in `Catalog/`.

The `Reports/` use cases are read-only: they read inquiries, products, sales and the stock ledger through `IAppDbContext` and
aggregate in memory, like `GetDashboardSummary`, so they add no tables. Every date is a Philippine date (`PhilippineTime`).
The two sales reports also read the cash counts (see "Payments and cash count" below).
The API accepts any `range` from 1 to 3650 days or `all` (`ReportRange`), not only the values in the `report_range_days`
setting, so editing that setting never breaks a page that is already open.

The `Sales/` use cases record, void and total sales. They add two tables (`Sales`, `SaleLines`) and no stored totals:

- **Domain.** `Sale` (`InquiryId`, `Status`, `SoldAt`, `SoldBy`, `VoidedAt?`, `VoidedBy?`, `VoidReason?`, its `Lines`), `SaleLine` (`ProductId`, `ProductName`, `Quantity`, `UnitPrice`, `UnitCost`) and `SaleStatus` (`Completed`, `Voided`, stored as a string like the other enums). A line freezes the name, unit price and unit cost at the moment of sale, so later product edits never rewrite history. `Inquiry` gains a `Sales` collection; the inquiry's status is not changed to anything new: a sold inquiry is a `Closed` inquiry that has a completed sale.
- **One completed sale per inquiry.** `Sales` has a **partial unique index** on `InquiryId` where `Status = 'Completed'`. A voided sale stays on record, so the same inquiry can be sold again; two concurrent sales of one inquiry cannot both commit (the loser gets a unique violation, which `RecordSale` recognises with `DbErrors.IsUniqueViolation` and reports as `409 This inquiry is already sold.`). The `AddSales` migration creates the tables and the index and inserts the `("Owner", "sales")` grant once.
- **`StockLedger` is the shared ledger rule.** `Inventory/StockLedger` (internal to Application) holds what every writer of stock movements shares: the sign rule for a reason (`SignError`: Received and Returned positive, Sold, Damaged and Expired negative), `OnHandAsync` (stock is the sum of the movements) and `Entry` (builds a movement). `RecordStockMovement`, `RecordSale` and `VoidSale` all use it, so a sale writes exactly the movements a manual `Sold` movement would.
- **Lock order.** The order everywhere is **inquiry rows first, then product rows in ascending id order**. `RecordSale` opens a transaction, locks the inquiry with `LockInquiryAsync`, then every product row with `LockProductAsync`; `VoidSale` locks its product rows the same way; `UpdateInquiryStatus` and `UpdateInquiriesStatus` open a transaction and lock the inquiry row(s) (several in ascending id order) before the sold check and the write. Both locks are `FOR NO KEY UPDATE`: they exclude other lockers and updaters of the row, but not the `FOR KEY SHARE` lock a foreign-key check takes when a concurrent insert (a public inquiry listing the products) references it, so those inserts cannot deadlock with a multi-product sale or void. Two sales (or a sale and a manual movement) that share products can never wait on each other in a cycle, and a reopen cannot interleave with a sale of the same inquiry (`RecordSale` also always writes the Closed status, even when the row was loaded already Closed). Only after the locks does `RecordSale` re-check "already sold" and the stock on hand (a shortage is `409 Not enough stock for {product}. On hand: {n}.` and the transaction rolls back, leaving no movement, no sale and the inquiry unchanged), and `VoidSale` re-read the sale (so a concurrent void already committed is seen as `409 This sale is already voided.`). Lines for the same product are summed before the stock check.
- **What a sale writes.** In one transaction: one `Sold` movement per line (note `Sale of inquiry {first 8 characters of the id}`), the `Sale` with its frozen lines, and the inquiry set to `Closed`. `VoidSale` writes one `Returned` movement per line (note `Void of sale of inquiry …`), then sets `Voided`, `VoidedAt`, `VoidedBy` and `VoidReason` (1 to 500 characters after trimming). The notes come from `SaleNotes`, so a movement can be traced to its inquiry.
- **Inquiry rules.** `InquiryDto` carries `Sale` (`SaleDto`: no cost anywhere) for the completed sale only, loaded by `InquiryQueries.WithItemsAndSale`. `UpdateInquiryStatus` and `UpdateInquiriesStatus` refuse a move to New or Contacted (Reopen) with `409` while a completed sale exists; the bulk use case refuses the whole batch and changes nothing.
- **The summary is everything computed.** `GetSalesSummary` reads the completed sales in the period and sums `Quantity * UnitPrice` (revenue) and `Quantity * UnitCost` (cost) in the database; `profit = revenue - cost` and `margin = profit / revenue` as a fraction rounded to 4 decimals (`null` when revenue is 0). Nothing is stored as a running total, so a void changes every figure at once. `SalesPeriodRules` maps `today`, `7d`, `month` (the default) and `all` to the start of the period: Philippine midnight (via `PhilippineTime`) returned as a UTC instant (`from`), because Npgsql only writes UTC instants. The existing dashboard summary is untouched; "Inventory value" there stays stock on hand.
- **Sales without an inquiry.** `Sale.InquiryId` is nullable, `Sale.Source` says where the sale came from (`Inquiry` is set only by `RecordSale`; a check constraint, `CK_Sales_InquiryId_Source`, keeps the two in step) and `Sale.CustomerName` holds an optional name. `RecordSale` and `RecordWalkInSale` share `SaleWriter`: price limits, product locks in ascending id order, the stock check, batches, frozen lines and movements. `SaleNotes` names the sale instead of the inquiry when there is none.
- **A resend records nothing.** The client makes the sale's id. `RecordWalkInSale` looks for it before validating, again after the product locks, and once more when the insert hits the primary key (the same id sent at once with other products), and answers with the stored sale (`200`, not `201`). A caller without `sales` gets that answer only for a sale without an inquiry from today or the last hour; for any other recorded id it is a `409` without sale data, so an id cannot be used to read older sales.
- **Today only without `sales`.** `ListSales` forces the period to today and `GetSale` answers 404 for an earlier sale unless the caller holds `sales` (`SaleQueries.SeesEveryDay`). Days are Philippine days, as in the summary.
- **Access.** The `record_sales` and `sales` permissions are registered after `inquiries` in `Permissions.All` (the menu and Roles order). `SalesEndpoints` maps `/api/admin/sales` in two groups: `GET /`, `POST /`, `GET {id}` and `GET product-options` require `record_sales`; `GET summary`, `POST {id}/void` and `PUT {id}/payment` require `sales`; the sale-draft and record-sale routes sit in `InquiryEndpoints`, under `inquiries`, so staff can record sales without the Sales module.

Payments and the cash count live in `Sales/` and add the columns `Sales.PaymentMethod` (stored as text, null = not recorded) and `Sales.PaymentReference` (up to 60) through the `AddSalePayment` migration, and the table `CashCounts` through `AddCashCounts`. There is no new permission and no new package.

- **One rule for a payment** (`SalePayment`). `RecordSale`, `RecordWalkInSale` and `ChangeSalePayment` all read the method and reference through it: the method is required (400 on `paymentMethod`, "Choose how it was paid."; names in any case, never numbers), the reference is trimmed, at most 60 characters and dropped for Cash. A check constraint (`CK_Sales_PaymentReference`) refuses a reference on cash or on no method. The column is nullable only for sales from before; cash received and change are not sent to the API at all.
- **Correcting** (`ChangeSalePayment`, `PUT /api/admin/sales/{id}/payment`, `sales`). It locks the sale's product rows in ascending id order, as a void does, then reads the sale, so a committed void is seen and refused with `409`. Unchanged values save and audit nothing; otherwise `sale.payment_changed` with before and after.
- **One calculation of the day's cash** (`CashLedger.ByDayAsync`). Per Philippine day, from the cash sales on record now: `Sales` is every cash sale made that day, voided ones included, and `Refunds` every cash sale voided that day, whenever it was made. So a void gives the cash back on the day of the void. One query, so both sums see the same sales. `expected = starting cash + cash sales - refunds - cash out` and `difference = counted - expected` (`CashCount`); amounts are net of senior/PWD discounts.
- **Stored with the count.** `CashCounts` keeps the bills, coins, starting cash, cash out and reason, the cash sales and refunds at the time, who and when, a unique `Date` and `Attempt`. `CashCountDto.From(count, sums)` adds `SalesChanged` (the sums differ now) and `DifferenceNow`; the stored count is never rewritten by a later sale.
- **The expected amount stays hidden until counted.** `GetTodaysCashCount` answers `{ date, defaultStartingCash, count }`, and with no count for today it computes and sends no sum at all. `ListCashCounts` returns only days before today.
- **Two counts at once** (`SaveCashCount`). The request carries the date it counted and the attempt it replaces (null for a first count). Another date is `409` "The day has changed. Count today's cash."; an attempt that is not the stored one is `409` "Someone already counted today. Check their count first.". Of two saves that both pass that check, the unique index on `Date` (first counts) or the concurrency token on `Attempt` (recounts) lets one commit, and the other is reported with the same message (`DbErrors.IsLostRace`). A sale recorded between reading the sums and saving shows as "Sales changed after this count".
- **Audit.** `cash.counted` or `cash.recounted` is recorded in the same save; a recount lists every figure it changed.
- **The reports use the same figures.** `GetDailySales` (each day's `difference`, `differenceNow`, `salesChanged`) and `GetSalesDay` (the whole count) build them with `CashLedger` and `CashCountDto`, so the report and the cash count page cannot disagree. Their `payments` (`SalesDays.Payments`) group completed sales only, so they add up to revenue; methods in enum order, not recorded last.
- **Routes.** `CashCountEndpoints` maps `/api/admin/cash-counts` under `record_sales`: `GET /today` and `PUT /today`, and `GET /` (paged, `sort` of `date`, `expected`, `counted`, `difference` or `countedBy`, `from`, `to`), which requires `sales` as well. `GET /api/admin/sales` gains `payment=` (a method or `none`) and the `payment` sort (not recorded last), and `SaleDto` and `SaleSummaryDto` carry `paymentMethod` (the former also `paymentReference`).
- **Setting.** `cash_count_starting_cash` (`Decimal`, default 0, 0 to 1,000,000) is a built-in setting, added by the seeder.

Batches and expiry live in `Inventory/` (with a few lines in `Sales/`, `Catalog/`, `Dashboard/` and `Notifications/`) and add two tables (`StockBatches`, `SaleLineAllocations`), the column `StockMovements.BatchId` and the column `Products.TracksExpiry`, through the `AddStockBatches` migration. Nothing is backfilled: every existing product starts untracked.

- **Tables.** `StockBatches` (`StockBatch`: `ProductId`, `LotNumber`, `LotKey`, `ExpiryDate` as a `date` (null only for an `OPENING` batch nobody has dated), `CreatedAt`). `LotKey` is the lot number trimmed and upper-cased (`StockBatch.KeyOf`); the unique index is (`ProductId`, `LotKey`), so `a1` and `A1 ` are one lot, and there is an index on `ExpiryDate`. The foreign key to `Products` restricts delete: a batch is never deleted, it is history once it has movements. `SaleLineAllocations` (`SaleLineAllocation`: `SaleLineId` cascade, `BatchId` restrict, `Quantity`) records which batches a sale line took from, so a void can return to them.
- **The ledger gains a `BatchId` dimension.** `StockMovement.BatchId` (nullable, indexed, foreign key to `StockBatches`, restrict delete) says which batch a movement belongs to. The ledger is still the only source of truth and still append-only: a batch's balance is the sum of the movements that point at it (`StockLedger.BatchOnHandAsync`), stock on hand is still the sum of every movement of the product. **Invariant: for a tracked product the batch balances add up to stock on hand; an untracked product's movements have no batch.** Every writer keeps it: `RecordStockMovement` requires a batch for every movement of a tracked product, `RecordSale` and `VoidSale` write per-batch movements, and `UpdateProduct` moves unbatched stock into the opening batch (below).
- **Opening batch.** Turning `TracksExpiry` on in `UpdateProduct` (under the product row lock, after reloading the product) sums the product's movements without a batch; when that is above zero it adds the batch `OPENING` (`StockBatch.OpeningLot`, no expiry date; found or created by `StockLedger.GetOrCreateOpeningAsync`) and **two Adjustment movements of equal and opposite size**, one without a batch (`-n`) and one in `OPENING` (`+n`), note "Moved into batch OPENING when expiry tracking was turned on". Stock on hand does not move and the ledger stays append-only. The audited change set gains `Tracks expiry` and, when units moved, `Opening batch`. Turning it off is refused with `409` while any batch still has stock ("Move or write off the stock in its batches first.").
- **Receiving and other movements** (`RecordStockMovement`). For a tracked product, `Received` takes `lotNumber` and `expiryDate`: a matching lot with the same expiry date is topped up, the same lot with another date is refused on `expiryDate` ("Lot {lot} already expires on {yyyy-MM-dd}."), a new lot creates the batch; the date must be today or later and within `ExpiryRules.MaxYearsAhead` (20) years. Every other reason needs a `batchId` of this product (400 "Choose a batch." / "Batch not found for this product."), and the batch balance may not go below zero ("Not enough stock in this batch. In batch: {n}."). A batch, lot or date sent for an untracked product is refused ("This product does not track expiry."). The use case reads `TracksExpiry`, takes the product lock, re-reads it, and answers `409` if another request switched tracking in between. `UpdateBatch` edits only the lot number and expiry date (the date may be in the past) and records `batch.updated`; a lost race on the unique index is reported as the same "already exists" message.
- **FEFO allocation** (`BatchAllocator`). `RecordSale` locks the products (ascending id, as before), then for each tracked product builds a `BatchPool` from the batches that are sellable today: balance above zero and no expiry date or an expiry date on or after today, ordered by expiry date ascending, undated last, then lot number. The lines of one product share that pool (`Take(quantity)` returns the slices, or `null` and takes nothing when the pool is short), so two lines for the same product cannot both take the last units. A shortfall fails the whole sale with `409` "Not enough unexpired stock for {product}. Available: {n}." (the pool's size; on hand may be higher). A sale writes one `Sold` movement and one `SaleLineAllocation` per slice. Untracked lines work as before ("Not enough stock for {product}. On hand: {n}."). `VoidSale` writes one `Returned` movement per allocation, back into the same batch; a tracked line with no allocations (sold before the product tracked expiry) returns to the product's `OPENING` batch, created when missing.
- **`ExpiryRules` is the single definition.** `Inventory/ExpiryRules` (internal to Application) holds what "today", "expired" and "expiring soon" mean, so the dashboard, the Products filter, the bell and the batch list cannot disagree: `Today(clock)` is the Philippine date (`PhilippineTime.DateOf`); `StatusOf(expiry, today, alertDays)` is `Expired` when the date is **before** today (a batch is sellable on its expiry date and expired from the day after), `ExpiringSoon` when it is from today to today plus `expiry_alert_days` inclusive, otherwise `Ok` (a null date is always `Ok`); `FlaggedAsync` returns every batch with a balance above zero and an expiry date on or before today plus the alert days, soonest first (expired and expiring-soon batches together; the caller splits them by comparing the date with today). `GetDashboardSummary` (the four counts and `ExpiryList`, capped by `dashboard_expiry_list_size`), `ListProducts` (the `expiry=expired|soon` filter), `NotificationFeed` (the bell) and `ListBatches` (status per batch) all call it. A batch with no expiry date is never flagged and is sold last.
- **Settings.** `expiry_alert_days` (default 90, 1 to 730) and `dashboard_expiry_list_size` (default 10, 1 to 100) are built-in settings in `SettingDefinitions`, read through `ISystemSettings`.
- **Stock counts ignore expiry.** Stock on hand, low stock and the shop's availability still count every unit, expired ones included, until they are written off with an `Expired` movement (the dashboard's Write off posts one for the batch's whole balance through the ordinary stock-movement route).
- **Routes.** `StockEndpoints` adds, under `products`: `GET /api/admin/products/{id}/batches` (`ListBatches`: every batch, empty ones included, soonest expiry first with undated last, each `{ id, lotNumber, expiryDate, quantity, status }`) and `PUT /api/admin/products/{id}/batches/{batchId}` (`UpdateBatch`, body `{ lotNumber, expiryDate }`). The stock-movement request gains `batchId`, `lotNumber` and `expiryDate`, and a stock movement in the responses gains `batchId` and `lotNumber`. `GET /api/admin/products` gains `expiry=expired|soon`; the admin product JSON and `ProductRequest` gain `tracksExpiry`; `GET /api/admin/dashboard/summary` gains the expiry fields.
- **The bell** reads the same definitions through `NotificationFeed`; its read state is described in "Notification read state" below.
- **Concurrency and audit.** Movements, sales and voids lock the product row before reading the ledger, and batch balances are read under the same lock, so two sales cannot both take the last units of a batch. Receiving a new lot adds the lot to the existing `stock.moved` summary (`Received: +20 × Vitamin C (lot VC-2301)`); editing a batch records `batch.updated` (area Stock) with a before and after change set.

Product photos live in `Catalog/` and add one table (`ProductPhotos`: `ProductId` as primary and foreign key, deleted with the product, `Content`, `ContentType`) and one column (`Products.PhotoUpdatedAt`), through the `AddProductPhotos` migration:

- **Routes.** `PUT /api/admin/products/{id}/photo` (the body is the picture itself) and `DELETE` on the same address need `products` and return the product; `GET /api/catalog/products/{id}/photo` is public and not rate limited.
- **Checks.** JPEG, PNG or WebP, decided from the first bytes (`PhotoFormat.Detect`), never from the declared type; at most 1,048,576 bytes, and the endpoint never reads more than one byte over that into memory. The server does not resize: the browser does.
- **One address rule.** Every DTO's `imageUrl` is `PhotoAddress.For`: `/api/catalog/products/{id}/photo?v=<PhotoUpdatedAt ticks>` when there is a photo, else the old `ImageUrl` link, else null. The product form no longer takes or changes `imageUrl`. Removal clears the photo and the old link.
- **Caching.** With a `v` in the address the photo is served with `Cache-Control: public, max-age=31536000, immutable` (a new photo has a new address), without one with `no-cache`; always with `X-Content-Type-Options: nosniff`.
- **Writes.** Both run under the product row lock in a transaction and record one audit entry (`product.photo_uploaded`, `product.photo_removed`), without the image. Removing when there is nothing to remove records nothing.

Purchasing lives in `Purchasing/` and adds three tables (`Suppliers`, `PurchaseOrders`, `PurchaseOrderLines`), a sequence for order numbers and `StockMovements.PurchaseOrderLineId`, through the `AddPurchasing` migration, which also grants `purchasing` to Owner and Staff once:

- **One stock path.** `ReceivePurchaseOrder` writes ordinary `Received` movements through `StockMovementWriter`, the same validation, batch handling and `stock.moved` audit entry as `RecordStockMovement`. It also adds to the line's `ReceivedQuantity`, sets the product's `CostPrice` to the line's unit cost when that is above 0 and differs, and records one `purchase_order.received` entry.
- **All or nothing, in one lock order.** A receipt is one transaction: it locks the order (`LockPurchaseOrderAsync`), then the products in ascending id order (the order sales use), and re-reads each product after its lock, so expiry tracking and cost price are current. Errors are collected for every line and the transaction rolls back if there is any. Status changes and edits lock the order row too, so of two callers the second sees what the first did (`409`).
- **No idempotency key.** A receipt posted twice is two receipts, up to the outstanding quantity; the client must not resend blindly.
- **On order.** `AdminProductDto.OnOrder` is the outstanding units on Ordered and Partly received orders, computed in the product projection, so the `products` front-end slice needs nothing from `purchasing`.

The bell's read state lives in `Notifications/` and adds one table (`NotificationReads`), through the `AddNotificationReads` migration, and one setting:

- **Notifications stay derived; only reads are stored.** There is no notifications table and no background job. `NotificationFeed` (internal) builds the live list on every request, one item per problem, keyed `(kind, subjectId)`: `batch-expired` and `batch-soon` per batch (`ExpiryRules.FlaggedAsync`, split by comparing the expiry date with today), `new-inquiry` per inquiry still in status New, `low-stock` per product (on hand at or below the reorder level) and `follow-up` per inquiry (`InquiryQueries.DueOn`). `products` covers the batch and stock kinds and `inquiries` the two inquiry kinds (`NotificationFeed.KindsFor` asks `IPermissionStore.Has`). The kind names live in `Domain/Notifications/NotificationKinds`.
- **Table.** `NotificationReads` (`NotificationRead`: `UserId` text, `Kind` up to 20 characters, `SubjectId` uuid, `ReadAt` timestamptz), primary key (`UserId`, `Kind`, `SubjectId`). No foreign key to users (identity ids are strings and users are deactivated, not deleted) or to the subject (a batch, a product or an inquiry).
- **Visibility** (`GetNotifications`). No record: unread. A record with `ReadAt` later than now minus `notification_read_retention_hours` (default 48, 1 to 720): read. Older: hidden, with the record kept as the marker, so it stays hidden while the problem lasts; the setting applies when the list is built. The records of **every user** for the caller's visible kinds (the kinds whose live set was computed; other kinds are never touched) whose `(kind, subject)` is no longer live are deleted in the same request (`NotificationFeed.ClearedAsync`, one query per kind; best effort: the rows go in one save, so a concurrent delete of any of them, a `DbUpdateConcurrencyException`, rolls it back, is ignored and the next request retries). The live set is global, so a fixed problem's records are cleared for everyone whenever anyone with the permission loads the bell, and a recurrence is new for all, even for someone who was not polling in between. A batch that passes its expiry date changes kind, so it is a new item. Lowering `expiry_alert_days` has the same effect on `batch-soon` items beyond the new horizon: they are no longer live, so their records are deleted, and raising the setting again lists those lots as new, unread notifications. Order: unread first, then kind, then expiry date, units on hand then name, follow-up date; at most 50 items (`GetNotifications.MaxItems`), with `UnreadCount` and `TotalCount` over all of them. The server sends numbers and names (`days`, `quantity`, `reorderLevel`, `lotNumber`, `customerName`); the front end writes the sentences.
- **Marking read.** `MarkNotificationsRead` (`POST /api/notifications/read`, 1 to 100 items; 400 on an empty or oversized list or an unknown kind) and `MarkAllNotificationsRead` (`POST /api/notifications/read-all`, every unread item, past the first 50 too) insert records for the signed-in user (`CurrentUser.Id`), only for items live and permitted for them now, and never touch an existing record, so reading again does not extend the retention. A racing insert of the same key (two tabs) is a unique violation (`DbErrors.IsUniqueViolation`): the save is retried one row at a time and the clashing row counts as already read.
- **Not audited.** Which notifications a person has read is personal screen state, not a business change, so marking one read writes nothing to the audit log: both use cases are on the `AuditGuardTests` exemption list and both routes are in `AuditWriteRouteGuardTests` with that reason. `GetNotifications` deletes cleared records but keeps its read (`Get...`) name: it removes nothing a person did.
- **Outside `/api/admin` on purpose.** Every `/api/admin` route group requires exactly one module permission (`RequirePermission`), and the bell mixes `products` and `inquiries`, so the three routes need only a sign-in and each use case filters by the caller's roles.

The inquiry follow-up (notes and a call-back date) lives in `Inquiries/` and adds one table (`InquiryNotes`) and one column (`Inquiries.FollowUpOn`, `date`, indexed), through the `AddInquiryFollowUp` migration:

- **Notes** are append-only (`AddInquiryNote`): trimmed text of 1 to 1000 characters, `CreatedAt` and the author's name copied at write time (`CurrentUser.Name`, then `Username`, then `"Unknown"`, as `Sale.SoldBy`). `InquiryDto` returns them newest first. They are not part of `WithItemsAndSale` (items x notes x sale lines would multiply the rows of the single query, and `AsSplitQuery` is EF Core Relational, off limits to Application): `InquiryQueries.NotesFor` reads them for the inquiry ids in hand in one extra query and every `InquiryDto.From(inquiry, notes)` caller passes them in.
- **The date** is a Philippine calendar day. `SetInquiryFollowUp` accepts `yyyy-MM-dd` from today up to 365 days ahead (today is `PhilippineTime.DateOf(clock.GetUtcNow())` with the injected `TimeProvider`), takes the inquiry row lock like a status change (`LockInquiryAsync` inside a transaction) and refuses to set a date on a Closed inquiry. Closing by any route (`UpdateInquiryStatus`, `UpdateInquiriesStatus`, `RecordSale`) clears it.
- **Due is defined once**, in `InquiryQueries.DueOn(today)`: `FollowUpOn != null && FollowUpOn <= today && Status != Closed`. `ListInquiries` and `ListInquiryCustomers` (the `FollowUpDue` flag of their query, set by `followUp=due` in `InquiryEndpoints`), `GetFollowUpCount` and `GetDashboardSummary` (`FollowUpsDue`) all use it, so the chip, the count and the dashboard card cannot disagree. With the flag, the flat list orders by `FollowUpOn` then `CreatedAt` then `Id` (newest first for the last two); the grouped list keeps its customer order and the due predicate joins the status and search filters in the matching set, so only due inquiries appear inside a customer while the per-customer counts cover the whole history.
- **Routing.** `GET /api/admin/inquiries/follow-up-count` is registered before the `{id:guid}` routes. Everything uses the existing `inquiries` permission.

The audit log (who did what, and when) lives in `Audit/` and adds one table (`AuditEntries`) and one permission (`audit`) through the `AddAuditLog` migration. Every write use case reports what it did to a small port, `IAuditLog`, and two read use cases serve the page:

- **The port.** `IAuditLog.Record(AuditRecord, actor?)` adds an entry to the unit of work; `RecordAndSaveAsync` adds it and saves at once. `AuditLog` (Application, scoped) stamps `At` from the injected `TimeProvider`, takes the actor from `ICurrentActor` (or the explicit `actor` argument: sign-in uses the account that signed in, before any token exists), copies the name as `CurrentUser.Name`, then `Username`, then `"Unknown"`, keeps the client IP on `SignIn` entries only, and cuts every text to its column limit instead of throwing. `ICurrentActor` is implemented in the Api by `HttpCurrentActor` (the authenticated user and `Connection.RemoteIpAddress` of the current request; registered in `Program.cs`), because Application may not see `HttpContext`. `ChangeSet` builds the before/after list: it formats values with the invariant culture (bool as `Yes`/`No`) and **skips a pair whose two sides read the same**, so an edit that changes nothing has no changes and records nothing. `AuditText` writes pesos (`₱1,234.50`) and days (`Mon, Dec 21`) the same on every machine.
- **Atomicity, two kinds.** (1) A use case that saves through `IAppDbContext` (sales, stock, products, categories, settings, inquiries, role access) calls `Record` **before its one `SaveChanges`**, so the change and its entry are committed in the same save (inside the same transaction where the use case already opens one) or not at all; a validation error, conflict, 404 or exception before the save leaves no entry. It never saves separately and takes no extra lock, so the lock order above is unchanged. (2) ASP.NET Identity saves accounts and the role store with its own context calls, so `CreateUser`, `UpdateUser`, `ResetUserPassword`, `UnlockUser`, `CreateRole`, `DeleteRole` and `Login` call `AuditLogExtensions.TryRecordAndSaveAsync` **after** the Identity call succeeded: a separate save whose failure is logged and swallowed, so a failed audit save never undoes the user's action and sign-in stays available. The entry is not part of the Identity change; the price of that rule is that a crash between the two saves can leave an account change without an entry.
- **No secret reaches an entry.** Use cases pass only what the entry shows: `ResetUserPassword` records the target's username, never the new password; `Login` records the username that was typed (trimmed, capped at 100 characters), never the password; a note's text is not copied. A custom (free-text) setting is the one place where a value is copied in clear text (before and after), so a secret must not be stored in a custom setting.
- **Read side.** `ListAuditEntries` filters by `From` and `To` (Philippine calendar days, both inclusive, turned into UTC instants with `PhilippineTime.Offset`), `ActorId`, `Role` (validated against the stored role names; it keeps the entries whose actor holds that role now, looked up through `IIdentityService`, because an entry does not store its actor's role), `Area` (validated against `AuditAreas.All`) and a text search over the summary, target label and actor name through `ITextSearch`, orders by `At` then `Id` descending (or by the `sort` column asked for) and pages with `Paging` (default 25, at most 100). `GetAuditFilters` returns the accounts that appear in the log (each once, under the name of its latest entry, with the roles it holds now), the distinct roles those accounts hold and `AuditAreas.All`; the page narrows users by role and roles by user from that one answer. `AuditEndpoints` maps `GET /api/admin/audit` and `GET /api/admin/audit/filters` in a group that requires `audit`; it has no write route.
- **Storage.** `AppDbContext` maps `AuditEntries` with the column lengths of the limits above, indexes on `At` (descending), (`Area`, `At` descending) and (`ActorId`, `At` descending), and `Changes` as `jsonb` (default `[]`) through a value converter, so the Application project does not need the EF Core relational package. Entries are never updated or deleted by any use case, and there is no purge. The `audit` permission is registered last in `Permissions.All`, is grantable to any role, and the migration inserts the `("Owner", "audit")` grant once (SuperAdmin holds every permission in code).
- **Guards.** `AuditGuardTests` (Architecture tests) fails when a public sealed use case with an `ExecuteAsync` whose name does not start with `Get`, `List` or `Is` does not take `IAuditLog`, unless it is on a short exemption list with a written reason (today `SubmitInquiry`, the anonymous public submission, and `MarkNotificationsRead` and `MarkAllNotificationsRead`, personal screen state); it also checks that every exemption is real and that the scan itself still finds the write use cases. `AuditWriteRouteGuardTests` (Api tests) lists every non-GET route of the running app and fails when a route is added or removed without editing the list, so a new write endpoint cannot ship without someone seeing the audit rule. Adding a write action therefore means: inject `IAuditLog`, record one entry before the save (or `TryRecordAndSaveAsync` after an Identity call), and add the route to the guard list.

`Common/` holds what every use case shares:

- `Result<T>`: `Success`, `Invalid` (a `ValidationErrors`), `NotFound`, `Conflict` (with a message) or `Unauthorized`
  (with a message). A value converts implicitly to a success and a `ValidationErrors` to an invalid result, so a use case
  simply writes `return dto;` or `return errors.Add("sku", "SKU already exists.");`.
- `ValidationErrors`: field-keyed messages; the keys are the camelCase names the client sent (`items[0].id`).
- `Paging` and `PagedResult<T>`.
- `Sorting`: `Parse` reads a paged list's `sort` and `dir` against the list's fixed column names (errors keyed `sort` and `dir`; null means the list's own order), and `OrderBy`/`ThenBy` overloads take a descending flag. Each list (`ListProducts`, `ListPurchaseOrders`, `ListAuditEntries`, `ListSales`, `ListCashCounts`) maps its names to expressions in a private `Sorted` method that always ends in a unique tiebreaker, so pages never repeat or skip a row, and puts missing values last.
- `DbErrors`: tells a lost race (unique violation, SQLSTATE 23505, or a concurrency conflict) from a real failure, using
  only `System.Data.Common.DbException.SqlState`, so no provider package is needed.

`Abstractions/` declares the ports, the interfaces the use cases need from the outside world:

| Port | What it is for | Implemented in Infrastructure by |
| --- | --- | --- |
| `IAppDbContext` | the entity sets, `SaveChangesAsync`, the change tracker, and the stock ledger's `BeginTransactionAsync` + `LockProductAsync` / `LockInquiryAsync` (row locks; the `SELECT ... FOR NO KEY UPDATE` SQL stays in Infrastructure) | `Persistence/AppDbContext` |
| `IIdentityService` | credential check with lockout bookkeeping and unlock, list, create and update users with their roles, password reset, session-stamp check, user counts per role, list, create and delete roles (plain `UserAccount` records, no `AppUser`) | `Identity/IdentityService` |
| `ITokenService` | issue an access token for a user | `Identity/TokenService` |
| `IPermissionStore` | `Has` / `For` from the in-memory grants, and the retried refresh after a write | `Caching/PermissionCache` |
| `ISystemSettings` | typed `GetInt` / `GetDecimal` / `GetIntList` from the in-memory settings, and a refresh | `Caching/SystemSettingsCache` |
| `IAuditLog`, `ICurrentActor` | record an audit entry (adds it to the unit of work, or adds and saves); who is calling and from which address | `AuditLog` (in Application itself, over `IAppDbContext`), and `Common/HttpCurrentActor` in the Api |
| `ITextSearch` | case-insensitive "contains" over chosen fields (PostgreSQL `ILIKE` with the wildcards escaped and the backslash escape character passed explicitly, so `%` and `_` in a term match themselves) | `Persistence/PostgresTextSearch` |

The use cases also take `TimeProvider` for the current time, and `CurrentUser` (the caller's id, username, name and roles,
read from the token by the API) when they need to know who is calling.

`DependencyInjection.AddApplication()` registers every use case (scoped).

### Infrastructure (`backend/src/MedicalDepot.Infrastructure`)

- `Persistence/`: `AppDbContext` (the same model, table and column names, indexes, lengths and conversions as before),
  `Migrations/` (all migrations, with their original IDs and SQL), `PostgresTextSearch`.
- `Identity/`: `AppUser`, `IdentityService`, `IdentitySeeder` (the built-in roles and the first Owner and SuperAdmin accounts; custom roles are never touched),
  `TokenService`, `JwtOptions`.
- `Caching/`: `PermissionCache` (fail-closed, serialised refresh, retried refresh after a write),
  `PermissionCacheRefresher` (reloads every `Rbac:RefreshSeconds`, default 30), `SystemSettingsCache`.
- `Seeding/`: `SystemSettingsSeeder`, `DemoDataSeeder`, and `DatabaseInitializer.InitializeDatabaseAsync`, which runs at
  startup: migrations (when `Database:MigrateOnStartup` is true), identity seed, settings seed, demo data (when
  `Seed:DemoData` is true).
- `DependencyInjection.AddInfrastructure()`: the DbContext on Npgsql, Identity (lockout after 3 failures in a row, lasting
  until `IIdentityService.UnlockUserAsync` lifts it, which only a SuperAdmin may call through `UnlockUser`; `IdentityService`
  shortens a SuperAdmin account's lock to 15 minutes, because nobody can unlock one; passwords of at least 8 characters,
  `RequireUniqueEmail = false`), the token service,
  the caches (each port resolves through its concrete cache, so a test that replaces `PermissionCache` or
  `SystemSettingsCache` replaces the port too), the hosted refresher and `TimeProvider.System`. Configuration is read
  lazily from the container, so `AddInfrastructure` takes no `IConfiguration`: test hosts override settings after
  `Program` has run.

### Api (`backend/src/MedicalDepot.Api`)

- `Program.cs`: the composition root. It calls `AddApplication()`, `AddInfrastructure()`, the JWT and permission-policy
  registrations, problem details and exception handling, the opt-in forwarded headers and rate limiting, runs
  `InitializeDatabaseAsync`, and maps the endpoints. No CORS policy is registered (unchanged).
- `Composition/JwtAuthentication.cs`: JWT bearer validation configured from Infrastructure's `JwtOptions`. Together with
  `Program.cs` this is the only Api code allowed to use Infrastructure types.
- `Endpoints/<Feature>Endpoints.cs`: thin (`PurchasingEndpoints` maps `/api/admin/suppliers` and `/api/admin/purchase-orders`, both requiring `purchasing`). Each handler binds the request, calls one use case and maps the `Result` to an
  HTTP response. Route, verb, status codes and JSON are exactly what they were before the refactor. `ReportEndpoints`
  maps `/api/admin/reports/*` (`options`, `top-inquired`, `demand-vs-stock`, `inquiry-volume`, `open-inquiries`, `sales`, `sales/{day}`) in a group
  that requires the `reports` permission (the two `sales` routes need the `sales` permission as well), and `SalesEndpoints` maps `/api/admin/sales` in two groups, one that requires
  `record_sales` (list, record, one sale, product options) and one that requires `sales` (`summary`, `{id}/void`, `{id}/payment`); `CashCountEndpoints` maps `/api/admin/cash-counts` (see "Payments and cash count" above); `AuditEndpoints` maps `/api/admin/audit` (`GET /`, `GET /filters`) in a group that requires `audit`; `StockEndpoints` also maps the batch routes (`GET` and `PUT /api/admin/products/{id}/batches`) under `products`; `NotificationEndpoints` maps `GET /api/notifications`, `POST /api/notifications/read` and `POST /api/notifications/read-all`, which are outside `/api/admin` and need only a signed-in user (see "Notification read state" above).
- `Common/`: API-only helpers: `ResultHttp` (the single `Result` to `IResult` mapping: 400 validation problem, 404, 409 and
  401 problems; `ToOk`, `ToCreated`), `ClaimsPrincipalExtensions.ToCurrentUser`, `HttpCurrentActor` (the audit log's `ICurrentActor`), `PermissionAuthorization` (one policy per
  permission, decided live by `PermissionHandler` through `IPermissionStore`; `RequirePermission`),
  `BadRequestExceptionHandler` (binding failures as field-keyed validation problems), `RateLimiting` and
  `RateLimitPolicies`.
- `appsettings*.json` stay here; no configuration key changed.

## The dependency rule, and why

Source code dependencies only point inward: Domain knows nothing, Application knows only Domain, Infrastructure and Api
know Application. Application still uses the database, the identity store and the token issuer, but through interfaces it
declares itself (the ports in `Application/Abstractions`), and Infrastructure implements them. That is dependency
inversion: the policy (the use cases) owns the contract, and the detail (EF Core, Npgsql, Identity, JWT) plugs into it.

What this buys:

- Business rules are in one place per operation, not spread over endpoint lambdas, and they can be unit tested with fake
  ports (see `MedicalDepot.Application.Tests`).
- The web layer cannot reach the database by accident: an endpoint can only call a use case.
- Provider-specific code (`ILIKE`, `FOR NO KEY UPDATE`, SQLSTATE handling, Identity, JWT) is isolated in Infrastructure.

The Api references Infrastructure only because `Program.cs` has to compose the application. `MedicalDepot.Architecture.Tests`
fails the build if `MedicalDepot.Api.Endpoints` or `MedicalDepot.Api.Common` touch an Infrastructure, EF Core, Npgsql or
Identity type.

EF Core itself is allowed in Application, on purpose: the ports expose `DbSet<T>` and the use cases use LINQ with EF's async
operators (`ToListAsync`, `AnyAsync`, `Include`). Wrapping those in repositories would add a lot of code for no gain here.
The database provider (Npgsql) and any raw SQL stay out.

## Request flow example: `POST /api/admin/products`

1. **Routing and authorization (Api).** `AdminCatalogEndpoints` maps the route in a group that `RequirePermission(Permissions.Products)`.
   `PermissionHandler` asks `IPermissionStore.Has(roles, "products")`; without it the caller gets 403 (401 when anonymous).
2. **Binding (Api).** Minimal APIs bind the JSON body to `ProductRequest` (an Application record) and resolve the
   `CreateProduct` use case from DI. A malformed body is turned into a field-keyed 400 by `BadRequestExceptionHandler`.
3. **Use case (Application).** `CreateProduct.ExecuteAsync` validates with `ProductRules` (SKU unique, lengths, price range
   from `ISystemSettings`, category exists, ...), builds the `Product` entity (Domain), picks a unique slug
   with `Slugger`, and saves through `IAppDbContext`. A unique violation on save (`DbErrors.IsUniqueViolation`) is retried
   with a fresh slug or reported as `sku: SKU already exists.`. It returns `Result<AdminProductDto>`.
4. **Persistence (Infrastructure).** `IAppDbContext` is the `AppDbContext`; EF Core and Npgsql write the row.
5. **Response (Api).** The endpoint calls `ToCreated(p => $"/api/admin/products/{p.Id}")`: 201 with a Location header and the
   DTO as JSON, or the 400 validation problem, exactly as before.

## Adding a feature or a use case

1. **Domain:** add or extend the entity or rule if the feature needs new state (plain C#, no attributes).
2. **Application:** add `Application/<Feature>/<Verb><Thing>.cs`: a `public sealed class` with a primary constructor taking
   the ports it needs and one `ExecuteAsync` returning `Result<T>`. Put its request/response records in the same file
   (or a shared one in the folder). Put all validation here, keyed by the camelCase field names the client sends.
   Register it in `Application/DependencyInjection.cs` (an architecture test fails if you forget).
3. **Ports:** if the use case needs something new from the outside world, declare an interface in
   `Application/Abstractions` and implement it in Infrastructure, registered in `AddInfrastructure()`. A new entity set goes
   on both `IAppDbContext` and `AppDbContext`.
4. **Audit:** a use case that writes data takes `IAuditLog` and records one entry for what it did (see the audit log above); `AuditGuardTests` fails the build otherwise.
5. **Api:** add the route in `Api/Endpoints/<Feature>Endpoints.cs` (call `Map<Feature>()` from `Program.cs` for a new file).
   The handler binds, calls the use case and maps with `ToOk()`, `ToCreated(...)` or `ToHttp(...)`. Protect admin routes
   with `RequirePermission(...)`; a new module also needs an entry in `Domain/Auth/Permissions.cs`.
6. **Tests:** contract tests through HTTP in `MedicalDepot.Api.Tests`; rule-level tests with fake ports in
   `MedicalDepot.Application.Tests`.

## Migrations

The context and the migrations live in Infrastructure; the Api project is the startup project (it holds the configuration
and the `Microsoft.EntityFrameworkCore.Design` package). From the repository root:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api
dotnet ef migrations has-pending-model-changes --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api
dotnet ef database update --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api
```

New migrations are generated into `Persistence/Migrations` with the namespace
`MedicalDepot.Infrastructure.Persistence.Migrations`. Moving the migrations did not change any migration ID or SQL, and
`__EFMigrationsHistory` stores only the IDs, so existing databases need nothing: `database update` is a no-op on an
up-to-date database. No `MigrationsAssembly` setting is needed because the migrations sit in the context's own assembly.

## Tests

All three projects run with `dotnet test` in `backend/`; the integration suite needs PostgreSQL (`MD_TEST_PG`, default
`Host=localhost;Port=5432;Username=postgres;Password=postgres`).

| Project | What it covers |
| --- | --- |
| `tests/MedicalDepot.Api.Tests` | The contract: integration tests through HTTP against a real, throw-away PostgreSQL database per test class (`ApiFactory`). Routes, status codes, JSON, validation messages, permissions, rate limits, caches, seeding and migrations, the recorded audit entries and the write-route guard (`AuditWriteRouteGuardTests`). This suite was not changed by the refactor except for `using` lines. |
| `tests/MedicalDepot.Application.Tests` | Fast unit tests with no database or host: Domain rules (`SettingDefinition`, the registries, `Slugger`), `Result`, `ValidationErrors`, `Paging`, `DbErrors`, and use cases driven through fake ports (`Login`, `GetMe`, `ListUsers`, `CreateUser`). |
| `tests/MedicalDepot.Architecture.Tests` | The dependency rule, checked on the project files and on the compiled assemblies (including the types used inside method bodies, read from the IL), that `AddApplication()` registers every use case, and the audit rule (`AuditGuardTests`: every write use case takes `IAuditLog` or is explicitly exempted). |
