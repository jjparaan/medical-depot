# Medical Depot

Mobile-first web app for a pharmacy and medical-equipment business: a public catalogue with inquiries for consumers, and permission-based tools (products, stock, suppliers and purchase orders, inquiries, sales with their payment method and an end-of-day cash count, dashboard, reports, users, system settings, roles, audit log) for staff, the owner, investors and a superadmin.

- Where the project stands and what is left: `docs/HANDOFF.md`
- Design: `docs/superpowers/specs/2026-12-04-medical-depot-design.md`
- Phase 1 plan: `docs/superpowers/plans/2026-12-04-phase1-foundation-catalog-inventory.md`

## Prerequisites

- .NET 10 SDK
- Node.js 20.18+ (Vite 6) — Node 22 LTS recommended
- PostgreSQL 17 on `localhost:5432` (user `postgres`, password `postgres`), or `docker compose up -d db`

## Run it locally

```powershell
# 1. API (creates and migrates the medical_depot database, seeds roles, the owner and the superadmin; demo data is
#    off by default: set Seed__DemoData=true on an empty database to get the sample catalogue, suppliers and order used by
#    the manual test plan)
dotnet run --project backend/src/MedicalDepot.Api        # http://localhost:5080

# 2. Web app (proxies /api to the API)
cd frontend
npm install
npm run dev                                              # http://localhost:5173
```

Development logins (development settings only; usernames are not case sensitive): `owner` / `Owner#12345` and `superadmin` / `Superadmin#12345`. Sign in at `/admin/login`. The owner adds staff and investor accounts under **Users**; only the superadmin sees **System Config** and **Roles**. The owner and superadmin also see the **Audit log** (see [Audit log](#audit-log)).

## Tests

```powershell
dotnet test backend/MedicalDepot.slnx      # needs PostgreSQL; override with $env:MD_TEST_PG
cd frontend; npm test; npm run typecheck
```

Each back-end test class creates and drops its own throw-away database.

## Configuration (production)

Set through environment variables (double underscore for nesting):

| Variable | Purpose |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Jwt__Key` | Signing key, at least 32 random characters |
| `Jwt__Issuer`, `Jwt__Audience` | Token issuer/audience (defaults in `appsettings.json`) |
| `Seed__OwnerUsername`, `Seed__OwnerPassword` | Creates the first owner on startup if no user with that username exists |
| `Rbac__RefreshSeconds` | How often the permission cache is reloaded in the background (default 30, minimum 1); bounds how long a failed refresh or another instance's change can go unnoticed |
| `Seed__SuperAdminUsername`, `Seed__SuperAdminPassword` | Creates the SuperAdmin account (full name "Super Admin") on startup if no user with that username exists; same password policy as every account |
| `Database__MigrateOnStartup` | `true` to apply EF migrations at startup (otherwise run `dotnet ef database update --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`) |
| `RateLimiting__InquiriesPerMinute` | Only the first value of the **inquiry_max_per_minute_per_visitor** system setting (default 10, clamped to 1-1000): used when that setting is first created; afterwards the System Config value wins |
| `RateLimiting__LoginPerMinute` | `POST /api/auth/login` attempts per client IP per minute (default 10); extra attempts get `429` |
| `ForwardedHeaders__Enabled` | `true` to trust `X-Forwarded-For` / `X-Forwarded-Proto` from the reverse proxy (default `false`) |

Notes:

- **Reverse proxy.** Serve the built SPA (`frontend/dist`) and the API from the same origin (proxy `/api` to the API) so no CORS configuration is needed. The proxy must also fall back to `index.html` for unknown non-`/api` paths, so deep links such as `/admin/products/{id}` work.
- **TLS.** The API does not redirect to HTTPS or send HSTS. Terminate TLS at the proxy, redirect HTTP to HTTPS and send `Strict-Transport-Security` there: passwords and bearer tokens travel in every request.
- **Client IPs and rate limiting.** The inquiry and login limiters are per client IP. Behind a proxy every request otherwise appears to come from the proxy, so all visitors would share one bucket. Set `ForwardedHeaders__Enabled=true` so the real address is read from `X-Forwarded-For`. This clears the trusted-proxy lists, so enable it **only** when the API is reachable exclusively through your proxy (otherwise a client could spoof its own address). Only the last address in `X-Forwarded-For` (the one your proxy added) is used.
- **Login lockout.** An account locks after 3 wrong passwords in a row (a correct password starts the count again) and stays locked until a SuperAdmin unlocks it on **Admin > Users**. SuperAdmin accounts, which nobody else can unlock, lock for 15 minutes instead. The login limiter slows repeated guessing from one address; it cannot stop a distributed attacker, and anyone who can reach the login page can lock a known username, so use non-obvious usernames for privileged accounts.
- **Product links.** A product's public URL slug is generated from its name only (`paracetamol-500mg`, then `paracetamol-500mg-2` for a duplicate name) and never changes, so the SKU, which is internal, never appears publicly.
- **Product photos.** A photo is uploaded on the product's edit page, stored in the database and served to anyone at `GET /api/catalog/products/{id}/photo?v=…` (cached for a year; without `v` the answer is `no-cache`). Do not upload anything private. **Upgrading:** one migration (`AddProductPhotos`) creates the `ProductPhotos` table and `Products.PhotoUpdatedAt`; existing image links keep showing until a photo replaces or removes them.
- **Inquiry statuses** can be moved freely (New, Contacted, Closed, and back), so a closed inquiry can be reopened, except an inquiry with a completed sale, which stays closed until the sale is voided (see [Sales](#sales)).
- **Inquiries by customer.** Visitors have no accounts, so the admin inbox groups inquiries into one customer when they share a phone number (compared by digits, so spaces, dashes and a `+63` prefix do not matter) or an email (case-insensitive); a chain of shared details links all of them. `GET /api/admin/inquiries/customers` returns one page of customers (most recently active first) with their whole-history counts and the inquiries matching the `status`/`search` filter; `PUT /api/admin/inquiries/status` moves several inquiries at once (up to 200). `GET /api/admin/inquiries` also takes `search` (name, phone or email). Grouping is a heuristic: someone who always uses different details appears as separate customers.
- **After first boot** remove `Seed__OwnerPassword` and `Seed__SuperAdminPassword` from the environment: they are only used to create the first accounts. (Nobody can change their own password in the app yet; other people's passwords are reset under [Managing users](#managing-users).)
- Never enable `Seed__DemoData` in production.

## System Config

A **SuperAdmin-only** page by default (`/admin/system-config`, permission `system_config`) lists the system's tunable settings (Name, Value, Remarks, Modified On). The superadmin edits Value and Remarks in place on as many rows as needed and saves them together (one request, all-or-nothing), or adds a setting with **Add setting**. Name is fixed once created, and **there is no delete by design**: settings can be edited but never removed. System Config is **reserved for SuperAdmin**: everyone else, the owner included, cannot see or call it (`/api/admin/settings` returns 403), and it cannot be granted to another role. The **Name**, **Value** and **Remarks** boxes above the table filter it as you type (all three together, ignoring case); they look at the saved text, and a row with unsaved edits stays in view whatever the filters say, so **Save** never sends a row you cannot see.

**Built-in settings** are created at startup if missing (an existing value is never overwritten) and are read by the code. A value must be a number (or, for `report_range_days`, a comma-separated list of numbers; or, for the three `store_` details, free text of up to 200 characters, which may be empty) in the range shown; otherwise the save is rejected with a message that states the range.

| Setting | Default | Allowed | Affects |
|---|---|---|---|
| `inquiry_max_quantity_per_line` | 999 | whole number 1-999 | Most units of one product on a single inquiry (the server rejects more; the shop's quantity box still stops at 999) |
| `inquiry_max_per_minute_per_visitor` | 10 | whole number 1-1000 | Inquiries one visitor (IP address) may send per minute |
| `dashboard_low_stock_list_size` | 10 | whole number 1-100 | Rows in the dashboard's low-stock list (the low-stock count is unaffected) |
| `shop_page_size` | 12 | whole number 1-48 | Products per page in the public shop when the client does not ask for a size (the app never does). The shop shows at most 48 per page |
| `admin_products_page_size` | 20 | whole number 1-100 | Products per page in the admin Products list when the client does not ask for a size |
| `stock_history_rows` | 200 | whole number 1-1000 | Recent stock movements shown per product |
| `product_max_retail_price` | 10000000 | number 1-1,000,000,000 | Highest retail **and** cost price (PHP) accepted when saving a product |
| `report_range_days` | `7,30,90` | 1 to 6 whole numbers of days (1 to 3,650), separated by commas | Day ranges offered on the Reports page; All time is always offered. Saved sorted and without duplicates (`90, 7,30,30` becomes `7,30,90`). |
| `expiry_alert_days` | 90 | whole number 1-730 | Lots with stock that expire within this many days (today included) count as **expiring soon**: the dashboard, the Products expiry filter, the batch badges and the notification bell all read it (see [Batches and expiry](#batches-and-expiry)) |
| `dashboard_expiry_list_size` | 10 | whole number 1-100 | Rows in the dashboard's expiring and expired stock list (the Expired and Expiring soon counts are unaffected) |
| `notification_read_retention_hours` | 48 | whole number 1-720 | Hours a notification you have read stays in the bell (plain, not shaded) before it is removed; it then stays removed while the same problem lasts. Changing it also applies to notifications already read |
| `store_vat_registered` | 0 | 0, 1 or 2 | 0 = not answered (**senior/PWD discount is off**), 1 = VAT-registered, 2 = not VAT-registered. It changes the discount sum (see [Senior/PWD discount and sales slip](#seniorpwd-discount-and-sales-slip)) |
| `store_name` | empty | text up to 200 characters | Printed on the sales slip |
| `store_address` | empty | text up to 200 characters | Printed on the sales slip |
| `store_tin` | empty | text up to 200 characters | Printed on the sales slip |
| `cash_count_starting_cash` | 0 | number 0-1,000,000 | Cash in the drawer at the start of the day; prefills the [cash count](#payments-and-cash-count) |

**Naming.** Setting names are lowercase snake_case grouped by an area prefix (`shop_`, `admin_`, `inquiry_`, ...). A new name is trimmed and lower-cased by the server (so `Shop_Foo` is stored as `shop_foo`), then must match `^[a-z][a-z0-9_]*$` and be at most 100 characters; names are unique regardless of case.

**Custom settings** (any other valid name; an older leftover row such as `Catalog.DefaultPageSize` keeps its name and is just a custom setting that can be ignored) are free text and **only stored**: nothing reads them yet.

Notes:

- **Cache.** Settings are read from an in-memory cache loaded at startup and refreshed after every successful save, so changes take effect immediately on the instance that handled the save. The cache is **process-local**: with more than one API instance the others keep the old values until they restart (or save a setting themselves).
- **Rate limit.** The inquiry limit is read on every request, but a visitor's counter is created on their first request and keeps its limit until it goes idle, so a new limit applies to new visitors and after a quiet minute. `RateLimiting__InquiriesPerMinute` only supplies the setting's first value; the login limit (`RateLimiting__LoginPerMinute`), lockout, JWT and password policy are not part of System Config.
- An invalid or missing stored value never breaks the app: the built-in default is used.
- `ModifiedOn` only moves for rows whose value or remarks really changed.
- **API note.** `PUT /api/admin/settings` takes `{ "items": [{ "id", "value", "remarks" }] }` and replaces both fields of every item it contains: an item that leaves out `remarks` (or sends it blank) **clears** the remarks. The web page always sends both. A malformed or unknown `id` is reported on `items[i].id`.
- **Upgrading.** This version adds the `AddSystemSettings` migration (the `SystemSettings` table) and the `RenameSettingsToSnakeCase` migration, which renames the seven built-in rows in place from the old dotted names (e.g. `Shop.PageSize` to `shop_page_size`), keeping their values, remarks and modified time (custom rows are untouched). Apply them before the API starts: set `Database__MigrateOnStartup=true` or run `dotnet ef database update --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`; otherwise startup fails when it seeds the built-in settings.

## Roles & access (RBAC)

Access is granted by **permissions**, and a permission is a **module**: it opens the module's screens and its API (read and write). Roles hold permissions; a user holds the permissions of all their roles. **System Config and Roles are reserved for SuperAdmin** (no other role can hold them) and **Users is reserved for Owner and SuperAdmin** (Staff, Investor and custom roles cannot hold it), so for Staff, Investor and custom roles the editable modules are dashboard, products, purchasing, inquiries, record sales, sales, reports and audit only. A stored grant that breaks either rule is ignored, so no migration is needed.

| Permission | Module | Covers |
|---|---|---|
| `dashboard` | Dashboard | `/admin/dashboard`, `GET /api/admin/dashboard/summary` (including the Expired and Expiring soon cards) |
| `products` | Products | Products, categories, stock movements and batches (`/api/admin/products`, `/api/admin/categories`, stock movements, `/api/admin/products/{id}/batches`, `/api/admin/products/{id}/photo`) |
| `purchasing` | Purchasing | `/admin/purchasing`, `/api/admin/suppliers`, `/api/admin/purchase-orders`, including receiving stock (see [Suppliers and purchase orders](#suppliers-and-purchase-orders)) |
| `inquiries` | Inquiries | `/api/admin/inquiries`, including the Mark-as-sold routes (`sale-draft`, `sale`) |
| `record_sales` | Record sales | `/admin/sales`: `GET` and `POST /api/admin/sales`, `GET /api/admin/sales/{id}`, `GET /api/admin/sales/product-options` (see [Sales](#sales)); `/admin/sales/cash-count`: `GET` and `PUT /api/admin/cash-counts/today` (see [Payments and cash count](#payments-and-cash-count)) |
| `sales` | Sales | Sales of earlier days on the Sales page, `POST /api/admin/sales/{id}/void`, `PUT /api/admin/sales/{id}/payment`, earlier cash counts (`GET /api/admin/cash-counts`, with `record_sales` as well), `GET /api/admin/sales/summary` and the dashboard's Revenue, Profit and Sales cards |
| `reports` | Reports | `/admin/reports`, `GET /api/admin/reports/*` |
| `users` | Users | `/api/admin/users` |
| `system_config` | System Config | `/api/admin/settings` |
| `roles` | Roles | `/api/admin/roles` |
| `audit` | Audit log | `/admin/audit`, `GET /api/admin/audit`, `GET /api/admin/audit/filters` (read-only; see [Audit log](#audit-log)) |

**Default grants** (what the migration installs):

| Role | dashboard | products | purchasing | inquiries | record_sales | sales | reports | users | system_config | roles | audit |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| SuperAdmin | yes | yes | yes | yes | yes | yes | yes | yes | yes | yes | yes |
| Owner | yes | yes | yes | yes | yes | yes | yes | yes | | | yes |
| Staff | | yes | yes | yes | yes | | | | | | |
| Investor | yes | | | | | | yes | | | | |

- **SuperAdmin is computed and locked.** It is granted every registered permission in code and has no stored rows, so a permission added in a future release reaches it automatically and nobody can lock the superadmin out. It cannot be edited on the Roles page or through `PUT /api/admin/roles`.
- **The Roles page** (`/admin/roles`, needs `roles`, so only the superadmin) shows the roles in a list on the left (name, user count, "K of M modules" and a dot for unsaved changes) and the selected role on the right: a header with its name and user count, then a checklist with one row per module (checkbox, label and description; eleven modules now, Audit log last). The System Config and Roles rows carry a "SuperAdmin only" pill and are disabled and unticked for every other role; the Users row carries an "Owner and SuperAdmin only" pill and is disabled and unticked for every role except Owner. Both cards have a maximum height and scroll inside themselves when there are many roles or modules, so the page does not grow; on a narrow screen (720 px or less) the list stacks above the detail. Selecting another role never loses edits: tick modules on as many roles as you like, then use the **one Save** for all of them (only changed roles are sent, atomically; **Discard** drops every edit). A role can be emptied: it then has no access and its users see "Your role has no access to any module yet."
- **Changes take effect immediately**, without signing in again: permissions are checked on every request against the stored grants, not read from the token. The web app re-reads `/api/auth/me` after you save a change to one of your own roles.
- **Custom roles.** The four built-in roles (SuperAdmin, Owner, Staff, Investor) cannot be deleted. The SuperAdmin adds and deletes other roles on the Roles page: **Add role** creates one, and **Delete** appears in the header of a custom role's detail panel (built-in roles have none); Add role and Delete are disabled while any role has unsaved ticks. After **Add role** the new role is selected. A new role starts with no modules. Names are 2 to 40 characters (letters, digits, spaces and hyphens) and unique ignoring case. A role with accounts cannot be deleted ("N accounts still have this role. Move them first."; "1 account still has this role. Move it first." for one). There is **no new migration**: custom roles are ordinary rows in the existing role and grant tables.
- **Assigning roles.** The Users forms offer Staff, Investor and each custom role whose modules are all modules the signed-in person holds (a SuperAdmin sees every custom role). An account on a custom role beyond the caller's modules is listed but cannot be edited, reset or unlocked by them ("That account has more access than you."). Owner and SuperAdmin accounts behave as before: the API refuses to create them, and only a SuperAdmin manages an Owner. Only the Owner and SuperAdmin reach these forms, and every module Staff and Investor hold is one the Owner holds, so the limit on custom roles only bites if the SuperAdmin takes a module away from the Owner (Staff and Investor stay assignable and manageable whatever the Owner then holds).
- **Cache.** Grants are read from an in-memory cache loaded at startup and refreshed after every successful save (a failed refresh is retried a few times with a short backoff; the save itself still succeeds). A background refresher also reloads the grants every `Rbac__RefreshSeconds` seconds (default 30, minimum 1), keeping the previous grants if a reload fails. So a revocation that was committed but not applied (a refresh that failed) takes effect within that interval, and with more than one API instance the others pick up a change within the same interval instead of waiting for a restart.
- **SuperAdmin account.** The Users page lists SuperAdmin accounts only to a SuperAdmin, so the Owner cannot see that they exist. If `Seed__SuperAdminUsername` names an account that already exists and is not a SuperAdmin (or equals `Seed__OwnerUsername`), startup logs an ERROR and carries on: the existing account is never promoted, so pick an unused username. If no user holds the SuperAdmin role at all, an ERROR is logged because System Config and Roles are unreachable. In production use a **non-obvious** `Seed__SuperAdminUsername` (not `admin` or `superadmin`): an account locks after 3 wrong passwords (a SuperAdmin account for 15 minutes), so a guessable admin username is a lock-out target for anyone who can reach the login page.
- **Seeding never re-adds a grant.** The `AddRolePermissions` migration inserts the defaults once; startup only creates missing roles and accounts. A role the superadmin has emptied stays empty after a restart.
- **API.** `GET /api/auth/me` and the login response return `permissions` (sorted in the table order above). `PUT /api/admin/roles` takes `{ "roles": [{ "name", "permissions": [..] }] }`, replaces the listed roles' grants atomically and answers with the same payload as `GET`; errors are keyed `roles[i].name` / `roles[i].permissions` (unknown role or permission, SuperAdmin, a role listed twice, missing `permissions`, or granting `roles` / `system_config` to a role other than SuperAdmin). A stored grant of those two modules to another role (a stale or hand-inserted row) grants nothing and is not shown. Two administrators saving the same role at once get a 409 and must review and save again. `GET /api/admin/roles` marks those modules `superAdminOnly: true` and returns `builtIn` for each role. Custom roles are managed with `POST /api/admin/roles` (`{ "name" }`), and `DELETE /api/admin/roles/{name}`, each answering the same payload as `GET /api/admin/roles`. `GET /api/admin/users/roles` returns the role names the caller may assign.
- **Upgrading.** This version adds the `AddRolePermissions` migration (the `RolePermissions` table plus the default grants). Apply it before the API starts: set `Database__MigrateOnStartup=true` or run `dotnet ef database update --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`; otherwise the API fails at startup. **The Owner no longer has System Config after the upgrade**: sign in as the SuperAdmin (set `Seed__SuperAdminUsername` and `Seed__SuperAdminPassword` before the first start of the new version) to use System Config and Roles (these two modules cannot be given to the Owner or any other role).
## Managing users

Only the Owner and SuperAdmin roles hold the **Users** module (the Roles page cannot grant it to Staff, Investor or a custom role), so only they can, from **Admin > Users**, add accounts (the **Add user** button opens a form) on Staff, Investor or a custom role, rename them, move them between those roles, deactivate or reactivate them, and set a new password for them. The accounts are listed in a table (cards on a phone).

- **Deactivating** keeps the account and its history but it can no longer sign in, and anyone signed in as that account is signed out at once (not when the 8-hour token would have expired). Reactivating restores sign-in.
- **Changing a role or resetting a password** also ends that person's current sign-in; they sign in again and get the new role or password. A password reset does **not** lift a lockout. The person is not told: share the new password with them yourself.
- **Locked accounts.** Three wrong passwords in a row lock an account (a **Locked** badge appears in the table). Only a **SuperAdmin** can lift it, with **Unlock account** in that user's Edit dialog; unlocking also clears the failed-attempt count. Someone who is locked is told so on the sign-in page ("Your account is locked after 3 failed sign-in attempts. Please contact an administrator to unlock it.", HTTP 403), including on the attempt that locks it. An unknown or deactivated username still gets the generic "Invalid username or password"; the trade-off is that the lock message confirms a username exists (and is locked) to anyone who triggers it. SuperAdmin accounts lock for 15 minutes and unlock by themselves.
- **Who can manage whom.** Nobody manages their own account here, SuperAdmin accounts cannot be changed by anyone (and the Owner cannot see them), and Owner accounts can be changed only by a SuperAdmin (name, active flag and password; the Owner role itself is never changed here). `GET /api/admin/users` returns `isActive`, `canManage`, `isLocked` and `canUnlock` for each account for the signed-in caller.
- **Sessions.** Every authenticated request checks that the account still exists, is active and carries the security stamp its token was issued with. This costs one primary-key lookup per request.
- **Upgrading.** This version adds the `AddUserIsActive` migration (an `IsActive` column, true for every existing account). Apply it before the API starts (`Database__MigrateOnStartup=true` or `dotnet ef database update --project backend/src/MedicalDepot.Infrastructure --startup-project backend/src/MedicalDepot.Api`). **Everyone is signed out once** because tokens issued before this version carry no security stamp.
- **API.** `PUT /api/admin/users/{id}` takes `{ fullName, role, isActive }` and returns the account; `POST /api/admin/users/{id}/password` takes `{ newPassword }` and returns 204; `POST /api/admin/users/{id}/unlock` (SuperAdmin only) returns the account. 403 means "not manageable" (the reason is the problem title), 404 an unknown id or an invisible SuperAdmin.

**Finding an account.** **Name** and **Username** filter the table as you type and **Role** keeps one role (the roles in use are offered); they apply together and ignore case.

## Sorting lists

Every list table in the admin area sorts by its column headers: click one to sort by it, again to reverse; an arrow marks the sorted column. On a phone, where tables become cards, a **Sort by** dropdown does the same; Products and Orders are cards on every screen, so they always have the dropdown. Users, System Config, suppliers, reports, batches, order lines and the lines of a sale are sorted in the browser; Export CSV keeps the report's own order. The paged lists are sorted by the server over the whole result, with `sort` (any case; anything else is a 400 keyed `sort`) and `dir` (`asc`, the default, or `desc`; otherwise a 400 keyed `dir`). Without `sort` a list keeps its own order. Rows without a value (no expected date, customer or user) come last either way.

| Route | `sort` | Own order |
| --- | --- | --- |
| `GET /api/admin/products` | `name`, `sku`, `category`, `price`, `stock` | name |
| `GET /api/admin/purchase-orders` | `created`, `number`, `supplier`, `status` (Draft to Cancelled), `expected`, `total` | newest first |
| `GET /api/admin/audit` | `at`, `area`, `details`, `by` | newest first |
| `GET /api/admin/sales` | `soldAt`, `customer`, `source`, `status`, `units`, `total`, `soldBy`, `payment` | newest first |
| `GET /api/admin/cash-counts` | `date`, `expected`, `counted`, `difference`, `countedBy` | newest first |

## Reports

Owner, Investor and SuperAdmin hold the **Reports** module by default (Staff does not); the Roles page can change that. Everything is read-only and computed from the existing inquiries, products and stock, so there are no new tables. An inquiry is interest, not a sale: every figure is **demand, not revenue** (revenue and profit come from recorded sales, see [Sales](#sales)).

A period selector at the top (the day ranges in the `report_range_days` setting, plus All time) applies to the first three reports. Dates and weeks (Monday start) are **Philippine time (UTC+08:00)**.

| Report | What it shows |
| --- | --- |
| Most inquired products | The 20 products on the most inquiries (an inquiry counts once however many lines it has for the product; Closed inquiries count). Also units, and how the count compares with the previous period of the same length ("up from 8", "down from 12", "new"; no comparison for All time). |
| Demand vs stock | Up to 50 products customers inquired about that are out of stock (stock 0 or below) or low (at or below the reorder level): the restocking list. Out of stock first. |
| Inquiry volume | A one-sentence reading first (the total for the period and whether it is up, down or the same as the period just before; "All of them came in the last N days" when the activity is all recent), then the busiest day (or week), the busiest weekday and the average per day (or week), then inquiries per day (periods up to 31 days) or per week (longer periods and All time) as columns, the busiest highlighted and a day with none a thin tick, and the weekday totals as seven small columns. Hovering, tapping or arrow-keying onto a column (or a weekday) names it on a line under the chart ("14 Dec: 1 inquiry"), which otherwise names the busiest one so it is never empty; every column with inquiries is numbered when that cannot crowd, and screen readers get the same text from each column's label. The first column can cover only part of a day or week. The API's `previousTotal` is the count for the period of the same length just before (null for All time). |
| Open inquiries by age | New and Contacted inquiries waiting under 1 day, 1 to 3, 3 to 7 and 7 or more days, and the 10 oldest. Not affected by the period selector. The "oldest" list shows customer names (not phone or email) to anyone holding the Reports module, including Investors, who have no Inquiries access by default. |

Each report has **Export CSV**, built in the browser from what is on screen. Text cells that begin with `=`, `+`, `-` or `@` are prefixed with `'` so a spreadsheet cannot run a product or customer name as a formula.

The API takes any `range` from `1` to `3650` days or `all` (not only the configured ones), so editing the setting never breaks a Reports page that is already open. `GET /api/admin/reports/options` returns the configured ranges and the one selected first (the configured value closest to 30 days).

**Upgrading:** one migration (`AddReportsPermission`) gives Owner and Investor the new permission, once; the `report_range_days` setting is created at startup. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

## Sales

Staff record sales that were **paid for outside the app** (there is no payment gateway, and the printed [sales slip](#seniorpwd-discount-and-sales-slip) is not an official receipt), either from an inquiry or on their own (counter, phone, chat). Recording a sale lowers the stock, closes its inquiry if it has one, and feeds the dashboard's Revenue and Profit; a mistaken sale is voided, which puts the stock back. An inquiry is interest; a sale is a separate, deliberate record.

- **Mark as sold.** Every inquiry without a completed sale has a **Mark as sold** action on the Inquiries page, whatever its status (a closed inquiry whose customer pays later can still be recorded). The dialog lists the inquiry's lines with the quantity and the product's current price filled in. Edit them: quantity `0` drops a line (the customer did not buy it) and at least one line must remain; a lower unit price is the discount; a quantity above the stock on hand shows a warning. Choose how it was paid (see [Payments and cash count](#payments-and-cash-count)). **Record sale** then writes, in one transaction, one `Sold` stock movement per line (note `Sale of inquiry` plus the first 8 characters of the inquiry id), the sale itself, and sets the inquiry to Closed. If any line lacks stock the whole sale is refused with `409` ("Not enough stock for {product}. On hand: {n}.") and nothing is written. For a product that tracks expiry the sale takes the soonest-expiring lots first and never an expired one ("Not enough unexpired stock for {product}. Available: {n}."; see [Batches and expiry](#batches-and-expiry)). The row then shows a **Sold** badge with the lines, the total, who sold it and when, and no Close, Reopen or Mark as sold actions.
- **New sale** (`/admin/sales/new`) records a sale that did not come from an inquiry. Choose the source (**Walk-in**, the default, **Phone**, **Chat** or **Other**), optionally type the customer's name, add 1 to 100 products with the search, each once, and choose how it was paid (see [Payments and cash count](#payments-and-cash-count)). Quantity is 1 to 999, the unit price starts at the product's price and can be edited, and a quantity above what can be sold now (unexpired stock only, for a product that tracks expiry) shows a warning. Unpublished products can be sold. Stock is checked and taken as for an inquiry sale; the ledger note is `Sale` plus the first 8 characters of the sale id. The date is always now.
- **Pressing Record sale again cannot sell twice.** The form creates the sale's id once, and the server records an id once. Without an answer (offline, a dropped connection, a server error) the form says at once that the sale could not be confirmed, and nothing is sent later on its own: stay on the form and press **Record sale** again. If the first try got through, that sale opens; if it was changed in the form or voided meanwhile, a warning says so instead of "Sale recorded.". Leaving the form loses its id, so look on the Sales page before entering the sale again; a failure that arrives after you left is shown as a message that stays until closed. The form cannot be edited while it is being sent.
- **The Sales page** (`/admin/sales`, **Sales list** under the **Sales** menu group after Inquiries) lists every sale, from an inquiry or not, voided ones included, newest first: time, customer ("Walk-in customer" without a name), source, how it was paid, total and who sold it. Filter by source, payment method, discount or customer name. Someone who also holds **Sales** can choose the period (Today, 7 days, This month, All time); **everyone else sees today's sales only** (Philippine day), in the list and by address. A sale's own page shows its lines, links to its inquiry (with the Inquiries module) and offers **Void sale** (with the Sales module).
- **Prices are frozen.** Each sale line keeps the unit price entered and the product's unit cost at the moment of sale, so later price edits never rewrite history. Cost is never sent to or shown on the Inquiries and Sales pages: cost and profit appear only in the sales summary, which needs the Sales module.
- **Void.** **Void sale** (on the sold row and on the sale's page) asks for a reason (required, up to 500 characters). One `Returned` stock movement per line puts the stock back (note `Void of sale of inquiry`, or `Void of sale` without an inquiry, plus the 8 characters; for a product that tracks expiry, back into the same lots the sale took from), the sale becomes Voided and drops out of every total, and the record stays. Its inquiry stays **Closed**; it can then be reopened or sold again. Voiding twice is a `409`.
- **Reopen is refused while a completed sale exists**: `PUT /api/admin/inquiries/{id}/status` and the bulk `PUT /api/admin/inquiries/status` answer `409` ("Void the sale before reopening this inquiry."; for several, "N of the selected inquiries are sold. Void their sales before reopening." and nothing in the batch changes). Closing an inquiry without a sale still means "closed, not sold".

| Action | Needs the module |
|---|---|
| Mark as sold (the dialog and recording the sale) | `inquiries` |
| Record a sale without an inquiry; see today's sales | `record_sales` |
| See sales of earlier days | `record_sales` and `sales` |
| Void a sale | `sales` for the API; the **Void sale** button sits on the Inquiries page and on a sale's page, so using it also needs `inquiries` or `record_sales` |
| Revenue, Profit and Sales cards on the dashboard | `sales` (and `dashboard`, the page they sit on) |

By default **Owner, Staff and SuperAdmin** hold **Record sales**, and only **Owner and SuperAdmin** hold **Sales**; the Roles page can grant either to any role (they are not SuperAdmin-only). So Staff can record sales without ever seeing a cost price, a **Void sale** button or the sales cards. The **Sales** menu group (**Sales list** and **Cash count**) belongs to Record sales. (A role holding only Sales has no screen of its own: the cards need the Dashboard module, and the Void button needs Inquiries or Record sales.)

**Dashboard.** Below the stock figures, a Sales section shows **Revenue**, **Profit** (with the margin as a hint) and **Sales** (the number of completed sales) for a period: **Today**, **7 days**, **This month** (the default) or **All time**. Days and months are **Philippine time (UTC+08:00)**: Today is the current Philippine day, 7 days is that day and the six before it, This month is the Philippine calendar month so far. Only completed sales count, and everything is computed from the sales when asked (nothing is stored as a running total, and there is no new System Config setting). **Inventory value (cost / retail)** keeps meaning stock on hand: a sold item leaves it and appears under Revenue, so the two never double-count.

| Route | Needs | What it does |
|---|---|---|
| `GET /api/admin/inquiries/{id}/sale-draft` | `inquiries` | The inquiry's lines with the product's current price and stock on hand (no cost): `{ items: [{ inquiryItemId, productId, productName, quantity, unitPrice, onHand }] }`. 404 for an unknown inquiry |
| `POST /api/admin/inquiries/{id}/sale` | `inquiries` | `{ lines: [{ inquiryItemId, quantity, unitPrice }], paymentMethod, paymentReference? }` records the sale and answers `201` with it. Quantity is a whole number 0 to 999, unit price 0 to 9,999,999.99 with at most two decimals; errors are keyed `lines`, `lines[i].quantity`, `lines[i].unitPrice`, `lines[i].inquiryItemId`, `paymentMethod` and `paymentReference`. `409` when the inquiry is already sold or stock is short |
| `POST /api/admin/sales` | `record_sales` | `{ id, source, customerName?, lines: [{ productId, quantity, unitPrice }], paymentMethod, paymentReference? }` records a sale without an inquiry. `id` is a new GUID made by the client; `source` is `WalkIn` (also when left out), `Phone`, `Chat` or `Other`; the name has up to 120 characters. `201` with the sale; `200` with the stored sale, unchanged, when the id is already recorded. Without `sales` only a sale without an inquiry from today or the last hour is answered that way, any other recorded id is a `409` that says nothing about the sale. Errors are keyed `id`, `source`, `customerName`, `paymentMethod`, `paymentReference`, `lines` and `lines[i].productId`, `.quantity` or `.unitPrice`; `409` when stock is short |
| `GET /api/admin/sales?period=&source=&payment=&search=&sort=&dir=&page=&pageSize=` | `record_sales` | A page of sales (20 by default, at most 100): `{ id, source, status, customerName, inquiryId, total, units, soldAt, soldBy, discountType, paymentMethod }`. `payment` is a method or `none` (not recorded). `period` is `today` (the default), `7d`, `month` or `all`, and is always today without `sales`; `source` can also be `Inquiry`; `search` matches the customer name. See [Sorting lists](#sorting-lists) |
| `GET /api/admin/sales/{id}` | `record_sales` | One sale. 404 for an unknown id, and without `sales` for one sold before today |
| `GET /api/admin/sales/product-options?search=` | `record_sales` | Up to 20 products by name or SKU: `{ id, name, sku, price, available }` (no cost) |
| `POST /api/admin/sales/{id}/void` | `sales` | `{ reason }` voids the sale and answers with it. 400 for a blank or over-long reason, 404 for an unknown sale, 409 when already voided |
| `GET /api/admin/sales/summary?period=today\|7d\|month\|all` | `sales` | `{ period, from, revenue, cost, profit, margin, salesCount }` over completed sales; `period` defaults to `month` and a bad value is a 400 keyed `period`. `margin` is `profit / revenue` as a fraction rounded to 4 decimals (`0.3333` is 33.3%), `null` when revenue is 0. `from` is the start of the period as a UTC instant (Philippine midnight), `null` for `all` |

`GET /api/admin/inquiries` and the customers listing also return each inquiry's completed `sale` (`{ id, inquiryId, source, customerName, status, total, soldAt, soldBy, lines[] }`, no cost) or `null`.

**Concurrency.** Sales are serialised per product: recording or voiding locks the affected products' rows (`FOR NO KEY UPDATE`, so a customer's inquiry that merely references the products is never blocked or deadlocked) in a fixed order, and checks stock on hand after the locks. The lock order everywhere is the inquiry row(s) first, then the product rows in ascending id order, so two sales cannot deadlock; the inquiry row lock also stops a status change (such as a reopen) from racing a sale and leaving a sold inquiry open. A partial unique index allows only one **completed** sale per inquiry: a second concurrent sale of the same inquiry gets the `409`, and after a void a new sale is allowed again. Two parallel sales of the last unit leave exactly one winner.

### Senior/PWD discount and sales slip

- **Set up first.** In **System Config** set `store_vat_registered` to 1 (VAT-registered) or 2 (not). While it is 0, the **Discount** choice on both sale forms is disabled and the server refuses a discount. Fill in `store_name`, `store_address` and `store_tin` for the slip (blank ones are left out).
- **Which products.** The product form has a **Senior/PWD discount** toggle. A new Medicine starts with it on and new equipment with it off; an existing product keeps its choice. The public catalogue does not show it.
- **The sum**, per eligible line, on `gross = quantity x unit price`, each step rounded to centavos, halves away from zero. VAT-registered: `base = gross / 1.12`, VAT removed `gross - base`. Not VAT-registered: `base = gross`. Discount `base x 20%`; to pay `base - discount`. A ₱112 medicine is ₱80.00 (VAT-registered) or ₱89.60 (not). Other lines are charged in full. Amounts are stored on the sale, so later changes to a price, product or setting never rewrite it.
- **On New sale and Mark as sold**: choose **Discount** (Senior citizen or PWD, one per sale), type the **Name on ID** (prefilled from the customer name) and **ID number**, and optionally the **BIR invoice no.** The form previews the sum and warns when an eligible line is already priced below the product's current price (give the larger of the two discounts, not both). Revenue, profit, list totals and sorting use what was charged.
- **Who sees the claim.** A sale shows the figures, claimant, ID number and invoice number. The Sales list has a **Discount** filter and a Senior/PWD badge, but never the ID number, which is not searchable and never goes into the audit log. Without **Sales** only today's ID numbers are shown (an older sale on an inquiry shows `—`).
- **Print slip** (on a sale's page and on a sold inquiry) prints only the slip, on A4 or an 80 mm receipt printer. It says **This is not an official receipt**; the store keeps issuing BIR invoices as before. A voided sale's slip says **VOIDED**.
- **API.** Both `POST` routes below also take `discount: { type: "Senior"|"Pwd", name, idNumber }` and `invoiceNumber` (up to 40 characters); errors are keyed `discount.type`, `discount.name`, `discount.idNumber` and `invoiceNumber`. `GET /api/admin/sales/store-info` (`record_sales` or `inquiries`) answers `{ storeName, storeAddress, storeTin, vatRegistered }`, `vatRegistered` null while unanswered. Product options and draft lines carry `discountEligible`; a sale carries `discountType`, `discountName`, `discountIdNumber`, `invoiceNumber`, `vatRemoved`, `discountAmount` (each line `vatRemoved`, `discountAmount`; `lineTotal` and `total` are net); `GET /api/admin/sales` takes `discount=senior|pwd|any`.
- **Upgrading:** the migration `AddSeniorPwdDiscount` turns it on for existing medicines; the four `store_` settings are created at startup.
- **Confirm with an accountant before use:** the sum and which products have it turned on. The app does not check prescriptions, the ID, or who the goods are for.

**Upgrading:** one migration (`AddSales`) creates the `Sales` and `SaleLines` tables and the partial unique index, and gives **Owner** the new `sales` permission, once (the seeder never re-adds a grant, so a role the SuperAdmin empties stays empty; SuperAdmin has every permission in code). Staff, Investor and custom roles do not get it: grant it on the Roles page. Existing databases get it from `dotnet ef database update`, or from API start-up in development (migrations apply on startup there). A second one (`AddWalkInSales`) makes a sale's inquiry optional, adds its source and customer name (existing sales become `Inquiry`) and grants `record_sales` to **Owner and Staff**, once; grant it to custom roles on the Roles page.

## Payments and cash count

Every sale records how it was paid, and at closing the cash in the drawer is compared with what the app expects. This is record keeping only: the app takes no payments and connects to no bank or e-wallet.

**Paid by.** New sale and Mark as sold require one of **Cash**, **GCash**, **Maya**, **Card**, **Bank transfer** or **Other**, shown as pills with nothing preselected ("Choose how it was paid."). For Cash, an optional **Cash received** shows the change or "Not enough"; it is a helper on screen only, never sent or saved, and never blocks recording. Any other method takes an optional **Reference number** (up to 60 characters, trimmed; dropped for Cash). One method per sale: no split payments and no paying later. The method shows on the sale page, the sale details on Inquiries, the printed slip ("Paid by GCash", then "Reference no. ..." when there is one) and the Sales list (a sortable **Paid by** column and filter).

- **Sales recorded before this** show **Not recorded**. Their slip has no "Paid by" line, and they count in no method and in no cash count. Voiding one therefore lowers no cash count, even if it was paid in cash: give it a method first.
- **Change payment** (the sale's page, needs **Sales**) corrects the method and reference, or gives an older sale one. A voided sale cannot be changed. Saving the same values changes and records nothing.

**Cash count** (`/admin/sales/cash-count`, needs **Record sales**) is one count a day for the whole store; days are Philippine calendar days. Staff enter how many ₱1000, ₱500, ₱200, ₱100, ₱50 and ₱20 bills there are (whole numbers 0 to 9,999), the coins as one amount, the starting cash (required, prefilled from `cash_count_starting_cash`) and any cash taken out, with what it was for (required when there is an amount, up to 200 characters). Money amounts may be typed with a peso sign and commas (`₱1,000`). The counted total updates while typing. **The expected amount is not shown, or sent by the API, until the day's count is saved.**

```
cash sales = total of cash sales made that day, voided ones included
refunds    = total of cash sales voided that day, whenever they were made
expected   = starting cash + cash sales - refunds - cash taken out
difference = counted - expected
```

So a void gives the cash back on the day of the void: a cash sale made and voided the same day cancels out, and one voided later lowers that later day, not the day of the sale. Totals are what the customer paid, after any senior/PWD discount.

- **The result** shows the bills, the sum (refunds and cash taken out with a minus sign), **Short by**, **Over by** or **The count matches**, and who counted and when. **Count again** reopens the saved values and replaces the count; it is available until midnight.
- **Two people at once.** A save that another count has overtaken is refused ("Someone already counted today. Check their count first.") and the page loads that count. A form left open past midnight is refused when saved ("The day has changed. Count today's cash."): a first count keeps what was typed for the new day, a recount starts again with an empty form.
- **Changes after a count.** The count keeps the cash sales and refunds it was compared with. If those sums differ now (a later sale, a void, a corrected method), the page and the report say "Sales changed after this count" with the difference as it is now. The saved count is not altered.
- **Earlier counts.** Someone who also holds **Sales** sees past days under today's: date, expected, counted, difference and counted by, with From and To filters, sorting, paging and the full count on **Details**. Others see only today's. A day that was not counted cannot be counted afterwards.

**Daily sales report** (Reports, which also needs **Sales** for this tab). The range table has a **Cash count** column ("Short ₱20.00", "Over ₱20.00", "Matches" or "Not counted", up to date with sales changed afterwards) and a **Payments** table of the number and total per method. A day shows **Paid by** on each sale, **Payments** (with **Export payments CSV**) and the day's cash count. Payments leave out voided sales, so they add up to Revenue; the Cash line can therefore differ from the count's cash sales when a sale was voided. The CSV of the range gains **Cash difference** (blank when not counted) and the day's sales CSV **Paid by** and **Reference**.

| Route | Needs | What it does |
|---|---|---|
| `PUT /api/admin/sales/{id}/payment` | `sales` | `{ paymentMethod, paymentReference? }` corrects the payment and answers with the sale. 400 keyed `paymentMethod` or `paymentReference`, 404 unknown, 409 for a voided sale |
| `GET /api/admin/cash-counts/today` | `record_sales` | `{ date, defaultStartingCash, count }`; `count` is null until today is counted |
| `PUT /api/admin/cash-counts/today` | `record_sales` | `{ date, replaces, bills1000, bills500, bills200, bills100, bills50, bills20, coins, startingCash, cashOut, cashOutReason }` saves or replaces today's count and answers with it. `date` is today as the `GET` gave it, `replaces` the attempt being recounted or null. 400 keyed by field, 409 when `date` or `replaces` is out of date |
| `GET /api/admin/cash-counts?from=&to=&sort=&dir=&page=&pageSize=` | `record_sales` and `sales` | A page of earlier days' counts (never today's), newest first |

The method values in the API are `Cash`, `GCash`, `Maya`, `Card`, `BankTransfer` and `Other`. The audit log (area Sales) records a payment correction, a count and a recount.

**Upgrading:** two migrations, `AddSalePayment` (`Sales.PaymentMethod` and `Sales.PaymentReference`, empty for every existing sale, which therefore shows **Not recorded**) and `AddCashCounts` (the `CashCounts` table); the setting `cash_count_starting_cash` is created at startup and no new permission is needed. **Recording a sale through the API now requires `paymentMethod`** (both `POST` routes answer 400 without it), so update any script or client that records sales and deploy the web app together with the API. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

## Inquiry follow-up

An inquiry only has a status, so a lead can go quiet. Staff can now keep **notes** on an inquiry and set a **follow-up date**, and the Inquiries page shows the day's calls in one click. It all sits inside the existing **Inquiries** module and permission (Staff and Owner hold it by default): there is no new permission and no new setting.

- **Notes.** Free text, 1 to 1000 characters after trimming, with the time and the author's name copied when it is written (like a sale's "sold by"). Append-only: no edit, no delete. Allowed on an inquiry in any status. They come back inside each inquiry, newest first.
- **Follow-up date.** One optional calendar day on the inquiry (a Philippine date, no time of day). Setting it again replaces it; clearing it sends `null`. A valid date is today up to 365 days ahead; a past date, a date more than a year out or anything that is not a real `yyyy-MM-dd` is a `400` keyed `followUpOn`.
- **Closed means no follow-up.** Closing an inquiry (one, several at once, or recording a sale) clears its date, setting one on a Closed inquiry is a `409` ("A closed inquiry has no follow-up."), and reopening does not bring the old date back. Marking an inquiry Contacted keeps it.
- **Due** means the follow-up date is **today or earlier (Philippine time)** and the inquiry is not Closed. The filter, the count and the dashboard card all use this one definition.
- **Where it shows.** The Inquiries page has a **Follow-up due (n)** filter chip next to All, New, Contacted and Closed (it lists due inquiries of any status; in the flat view, oldest follow-up date first, while in the grouped view, the default, customers keep their usual order and only the due inquiries are shown inside each), and the dashboard has a **Follow-ups due** card next to Open inquiries.

| Method and path | Needs | What it does |
|---|---|---|
| `POST /api/admin/inquiries/{id}/notes` | `inquiries` | `{ text }` adds a note and answers `201` with `{ id, text, createdAt, authorName }`. 404 for an unknown inquiry; 400 keyed `text` ("Note text is required.", "Note must be 1000 characters or fewer.") |
| `PUT /api/admin/inquiries/{id}/follow-up` | `inquiries` | `{ followUpOn: "yyyy-MM-dd" \| null }` sets, replaces or clears the date and answers with the inquiry. 404 unknown; 400 keyed `followUpOn` ("Pick today or a later date.", "Pick a date within a year.", "Date is invalid."; `null` or a missing property clears); 409 for a Closed inquiry (setting only) |
| `GET /api/admin/inquiries/follow-up-count` | `inquiries` | `{ due }`: how many inquiries are due |
| `GET /api/admin/inquiries` and `GET /api/admin/inquiries/customers` | `inquiries` | the new optional query `followUp=due` (any case) returns only due inquiries, oldest follow-up date first (the flat list orders by `followUpOn`, then newest created); in the grouped list only the due inquiries appear inside each customer, while the per-customer counts still cover the whole history. Any other value of `followUp` is ignored |

Each inquiry in those lists now also carries `followUpOn` (`"yyyy-MM-dd"` or `null`) and `notes`, and `GET /api/admin/dashboard/summary` gains `followUpsDue` (same definition as the count).

**Front-end behaviour.**

- **On each open inquiry row** (grouped or flat view) there is a follow-up line: "No follow-up set" with **Set follow-up**, or "Follow up {date}" with **Change**, plus an **Overdue** badge (date before today) or a **Due today** badge. The form opens the app's own calendar (teal, same look as the rest of the app; it starts on today, "today" being the Philippine day whatever the browser's time zone, and greys out earlier days and days beyond a year), then **Save**, **Clear** (only when a date is set) and **Cancel**. The calendar works with the keyboard (arrow keys, PageUp/PageDown, Escape). A date the server still refuses (one sent straight to the API, for instance) shows its message in a red alert and saves nothing. A Closed row shows no follow-up line, because closing clears the date.
- **Notes.** A **Notes (n)** button on every row, in any status, opens the thread (newest first, each with the author and time) and a box with **Add note**. Notes cannot be edited or deleted.
- **The chip.** **Follow-up due (n)** sits in the status group after Closed; n is the count of due inquiries (just "Follow-up due" while the count loads or if it fails, and the chip still works). Choosing it clears the status filter, so it lists due inquiries of any status, and it is shown pressed instead of All; choosing All, New, Contacted or Closed turns it off again. The count refreshes after every change made on the page (follow-up set or cleared, status change, sale), because it shares the page's `['admin', ...]` refresh.
- **The URL.** The chip follows the address: `/admin/inquiries?followUp=due` opens the page already on the chip (any other value is ignored), and choosing the chip adds `?followUp=due` to the address (turning it off removes it; the history entry is replaced, not added). So a link to it (the dashboard card, the notification bell) also works while the page is already open.
- **The dashboard card.** **Follow-ups due** sits right after Open inquiries and shows the same count as the chip. Anyone who can open Inquiries also sees a **View** link in the card, while the number is above 0, that goes to `/admin/inquiries?followUp=due`. An Investor (Dashboard but no Inquiries) sees the number without the link.

**Upgrading:** one migration (`AddInquiryFollowUp`) adds the `InquiryNotes` table and the `Inquiries.FollowUpOn` column. Nothing is seeded and no existing inquiry gets a date. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

## Batches and expiry

Medicines expire, so a product can keep its stock in **batches** (a lot number and an expiry date). It is **opt-in per product**: equipment and anything that never expires stays a single stock number, exactly as before. Nothing changes for existing products until someone turns tracking on, and there are no new permissions: it all sits inside **Products** (the alerts also inside **Dashboard** and **Inquiries**, see the bell below).

- **Turning it on.** The product form has a **Tracks expiry (lot numbers and expiry dates)** switch. A new product starts with it on when its type is Medicine (pharmacy) and off for equipment; you can change it, and an existing product keeps its setting. Switching it **on** for a product that already has stock creates one batch, lot `OPENING`, with **no expiry date**, holding the stock that had no batch. The ledger stays append-only, so two Adjustment movements of equal and opposite size (one without a batch, one in `OPENING`) move the units and **stock on hand does not change**. Edit that batch later to give it its real lot and expiry date. Switching it **off** is refused while any batch still has stock (`409` "Move or write off the stock in its batches first."); once every batch is empty it is allowed, the batches stay as history and new movements have no batch.
- **Receiving by lot.** In the product's Stock panel, **Received** shows **Lot number** and **Expiry date** instead of a batch. A new lot creates the batch; the same lot (ignoring case and surrounding spaces) with the same expiry date is topped up; the same lot with a different date is refused ("Lot {lot} already expires on {yyyy-MM-dd}."; a lot that has no date yet says to edit the batch to give it one). The expiry date must be today or later and no more than 20 years ahead.
- **Every other movement** (Sold by hand, Damaged, Expired, Adjustment, Returned) shows a **Batch** select ("Choose a batch"; each option shows the lot, expiry date and units on hand, and expired lots are listed too, because they are what gets written off; empty lots are offered only for movements that add stock, a Returned or an Adjustment increase, so a return can go back into a sold-out lot). A batch can never go below zero ("Not enough stock in this batch. In batch: {n}."). The stock history shows the lot of each movement.
- **Soonest-expiring first (FEFO).** **Mark as sold** takes each tracked line from the product's lots ordered by expiry date (a lot with no expiry date last, then lot number), writes one `Sold` movement per lot used and records which lots in `SaleLineAllocations`. **Expired stock is never sold**: a lot is expired from the day *after* its expiry date (it can still be sold on the expiry date itself), compared with today's Philippine date. If the unexpired lots cannot cover the quantity the whole sale fails with `409` "Not enough unexpired stock for {product}. Available: {n}." (stock on hand may be higher, because expired units stay on the shelf until written off). The Mark as sold dialog is unchanged; it just shows that message. **Void sale** puts the units back into the same lots (a sale recorded before the product tracked expiry returns to its `OPENING` lot, created if missing).
- **Definitions** (one place in the code, used everywhere; only lots with stock, only tracked products, "today" is the Philippine date): **expired** = expiry date before today; **expiring soon** = expiry date from today up to today plus `expiry_alert_days` inclusive. A lot with no expiry date is neither, and is sold last.
- **Editing a lot.** **Edit** on a row of the **Batches** table (lot number and expiry date; a past date is allowed, since stock may already have expired) is audited as `batch.updated`. A lot is never deleted; an empty one simply stops being listed unless **Show empty batches** is turned on.
- **Dashboard.** Two cards, **Expired** and **Expiring soon**, show the number of lots with the units as a hint, and the **Expiring and expired stock** list under them shows the soonest first (at most `dashboard_expiry_list_size` rows; expired rows come first because they sort first). The product name links to the product for someone who holds Products. **Write off** (on an expired row, shown only to someone who holds Products) asks in a dialog that names the lot and its units, and then records an Expired movement for the lot's whole balance (note `Written off: expired lot {lot}`) through the ordinary stock-movement endpoint.
- **Stock counts are unchanged.** Stock on hand, Low stock and the shop's availability still count every unit, expired ones included, until they are written off (physical stock is physical stock). The dashboard flags them until then; leaving expired stock out of the shop is not done yet.
- **Demo data** (with `Seed__DemoData=true`): Paracetamol, Ibuprofen, Amoxicillin, Multivitamin and Isopropyl alcohol start as tracked products whose lots add up to their stock: an expired lot (PCM500, `PCM-2301`, 40 units), lots expiring in 20, 45 and 60 days (`AMX-0907`, `PCM-2402`, `IBU-1108`) and lots that are fine, so the dashboard, the bell and a sale can be tried straight away. Vitamin C has no stock and stays untracked.

**The notification bell.** A bell at the right end of the admin top bar (on every screen size, next to the Menu button on a phone) lists what needs attention, **one notification per item**, whatever page you are on. Notifications are derived live from batches, stock and inquiries; the only thing stored is, per person, which ones they have read and when.

| Kind | Needs | One per | Text | Link |
|---|---|---|---|---|
| Expired lot | `products` | lot with stock whose expiry date is before today | "{Product}: lot {Lot} expired {n} day(s) ago" | the product page, `/admin/products/{id}` |
| Expiring lot | `products` | lot with stock expiring from today to today + `expiry_alert_days` | "{Product}: lot {Lot} expires in {n} day(s)", or "expires today" | the product page |
| Low stock | `products` | product at or below its reorder level | "{Product}: {q} left (reorder at {r})", or "{Product}: out of stock" | the product page |
| New inquiry | `inquiries` | inquiry whose status is still New | "New inquiry from {Customer}" | `/admin/inquiries?status=New` |
| Follow-up | `inquiries` | inquiry due today or overdue (see [Inquiry follow-up](#inquiry-follow-up)) | "Call back {Customer}, due today", or "Call back {Customer}, {n} day(s) overdue" | `/admin/inquiries?followUp=due` |

- **Unread and read.** A notification you have not read is shaded (a tinted row, bold text and a dot; screen readers hear "(unread)"). The badge counts unread notifications only (hidden at 0, "99+" above 99) and the button is named "Notifications, {n} unread". Clicking a row marks it read at once and follows its link. **Mark all as read** in the panel's header (disabled when nothing is unread) marks every unread notification, including any past the first 50. Read state is per person: what you read does not change anyone else's bell.
- **How long a read notification stays.** It stays in the list, plain, for `notification_read_retention_hours` (default 48) after you read it, then it is removed and stays removed while the same problem lasts.
- **A fixed problem disappears at once**, read or not (the lot is written off or sold, the product restocked, the follow-up handled). Its read records are cleared for everyone whenever anyone with the permission loads the bell, so if it comes back later it is a new, unread notification for each person, even one who was signed out in between. A lot that passes its expiry date turns from "expires in" into a new, unread "expired" notification. Lowering `expiry_alert_days` works the same way: expiring-lot notifications beyond the new window count as fixed, so they disappear and their read records are deleted, and raising the setting again shows those lots as new, unread notifications.
- **Order and size.** Unread first, then read; within each, new inquiries, expired lots, expiring lots, low stock, then follow-ups; new inquiries newest first, lots by expiry date, low stock by units on hand (fewest first), follow-ups by date (oldest first). At most 50 are listed, and the panel then says "Showing the first 50 of {n}"; the list scrolls inside the panel. With nothing to show the panel says **No new notifications** under a slashed-eye icon.
- **Who sees it, and when it refreshes.** Only the kinds the signed-in user may open; the bell is hidden for a user who holds neither Products nor Inquiries (an Investor). Escape or a click outside closes the panel and returns focus to the bell; on a phone the panel is a full-width sheet under the top bar. It refreshes every 60 seconds, when the window regains focus, after any change made in the app that can move it and after a System Config save, so a change made elsewhere (another person) can take up to a minute to show. Reading notifications is not recorded in the audit log: it is personal screen state.

The Products page can also open already filtered (for a bookmark or a shared link): `?expiry=expired|soon` and `?lowStock=1` set the **Expiry** select (Any, Expired, Expiring soon) and **Low stock only**, and changing either filter updates the address.

| Route | Needs | What it does |
|---|---|---|
| `GET /api/admin/products/{id}/batches` | `products` | `[{ id, lotNumber, expiryDate, quantity, status }]`; `status` is `Expired`, `ExpiringSoon` or `Ok` (a lot with no expiry date is `Ok`); soonest expiry first, none last; empty lots included. 404 for an unknown product |
| `PUT /api/admin/products/{id}/batches/{batchId}` | `products` | `{ lotNumber, expiryDate }` edits a lot and answers with it. 404; 400 keyed `lotNumber` (required, 50 characters, "Lot {lot} already exists for this product.") or `expiryDate` (required, within 20 years) |
| `POST /api/admin/products/{id}/stock-movements` | `products` | the existing body plus `batchId`, `lotNumber`, `expiryDate` (as above). Errors keyed `batchId` ("Choose a batch.", "Batch not found for this product.", "This product does not track expiry."), `lotNumber`, `expiryDate` and `quantityChange`; `409` if the product's tracking was switched while the request ran. Movements in the list and in the response carry `batchId` and `lotNumber` |
| `GET /api/admin/products` | `products` | gains `expiry=expired\|soon` (anything else is ignored) next to `lowStockOnly`; a product matches when it has a qualifying lot. The admin product JSON gains `tracksExpiry`, and `POST` and `PUT` take it |
| `GET /api/admin/dashboard/summary` | `dashboard` | gains `expiredBatches`, `expiredUnits`, `expiringSoonBatches`, `expiringSoonUnits` and `expiryList` (`{ productId, productName, sku, batchId, lotNumber, expiryDate, quantity, daysLeft }`, `daysLeft` negative for expired) |
| `GET /api/notifications` | any signed-in user | `{ items, unreadCount, totalCount }`: at most 50 items, unread first; each is `{ kind, subjectId, read, productId, productName, lotNumber, days, quantity, reorderLevel, customerName }` with `kind` one of `new-inquiry`, `batch-expired`, `batch-soon`, `low-stock`, `follow-up`; `days` is days since expiry, days left, or days overdue (0 = due today); `quantity` is the lot's units or the product's units on hand. Only the kinds the caller's permissions cover; the counts cover every notification. It sits outside `/api/admin` on purpose: the admin routes each need exactly one module permission, and this one mixes two |
| `POST /api/notifications/read` | any signed-in user | `{ items: [{ kind, subjectId }] }` (1 to 100) marks those read for the caller and answers 204. An item that is not live for the caller is ignored, and one already read keeps its first read time. 400 keyed `items` ("Choose at least one notification.", "Mark at most 100 notifications at a time.") or `items[i].kind` ("Unknown notification kind.") |
| `POST /api/notifications/read-all` | any signed-in user | marks every unread notification of the caller read; 204 |

The public catalogue API is unchanged.

**Upgrading:** one migration (`AddStockBatches`) adds the `StockBatches` and `SaleLineAllocations` tables, `StockMovements.BatchId` and `Products.TracksExpiry` (false for every existing product, so nothing changes until someone turns tracking on); the two settings are created at startup. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

**Upgrading (notification read state):** one migration (`AddNotificationReads`) adds the `NotificationReads` table (who read which notification, and when); the setting `notification_read_retention_hours` is created at startup. Nobody has read anything yet, so after the upgrade every notification starts unread.

## Suppliers and purchase orders

Stock can be bought from a supplier and received into stock against an order, so there is a record of who it came from, what is still on the way and what it cost. It is one module, **Purchasing** (permission `purchasing`, menu item after Products, with the tabs **Orders** and **Suppliers**). Owner and Staff hold it by default; custom roles start without it, and it does not need the Products module (an order's product search has its own route).

- **Suppliers.** Name (required, unique ignoring case and outer spaces), contact person, phone, email and notes. A supplier is never deleted, only made inactive (the **Active** box in the edit dialog). An inactive supplier cannot be chosen for an order and a draft that has one cannot be marked as ordered; orders already placed with it can still be received.
- **Orders.** An order (`PO-0001`; numbers come from a database sequence, so there can be gaps and a number is never reused) has a supplier, an optional expected date, notes and 1 to 100 lines, each a product (once per order), a quantity and a unit cost (prefilled with the product's cost price). The list filters by status and searches by order number or supplier name as you type; **Sort by** orders it by date created (newest first is the default), order number, supplier, status, expected date or total.

| Status | What can be done |
|---|---|
| Draft | **Edit** everything, **Mark as ordered**, **Cancel order** |
| Ordered | **Receive**, **Edit details** (expected date and notes), **Cancel order** |
| Partly received | **Receive**, **Edit details**, **Close short** (the rest will not arrive) |
| Received | nothing (an order closed short shows as **Received (short)**) |
| Cancelled | nothing |

- **Receiving.** **Receive** shows one row per outstanding line, prefilled with the outstanding quantity; `0` skips a line, and nothing above the outstanding quantity is accepted (extra units are a stock adjustment or a new order). A product that tracks expiry also needs a lot number and expiry date, checked as in the Stock panel; a line arriving in two lots is received twice. One receipt is all or nothing: each line adds an ordinary **Received** stock movement (note: the order number), and the order becomes Partly received or Received. The API takes no idempotency key, so the same receipt sent twice counts twice; the page disables **Receive** while it is sending, and if the answer is lost (network or server error) check the receiving history before trying again.
- **Cost price.** Receiving sets the product's cost price to the line's unit cost (latest cost, not an average). A unit cost of 0 (free goods) leaves it unchanged.
- **Product page.** The Stock panel shows **On order: n** beside On hand while units are outstanding on Ordered or Partly received orders.
- **Not there (yet):** undoing a receipt (use a stock adjustment), returns to suppliers, payments, printing or emailing an order.

| Method and path (all need `purchasing`) | What it does |
|---|---|
| `GET`, `POST /api/admin/suppliers`, `PUT /api/admin/suppliers/{id}` | list, add, edit (including `isActive`; send it, a missing value means active) |
| `GET /api/admin/purchase-orders?status=&search=&sort=&dir=&page=&pageSize=`, `GET /api/admin/purchase-orders/{id}` | the list (newest first, 20 a page; see [Sorting lists](#sorting-lists)) and one order with its lines and receiving history |
| `GET /api/admin/purchase-orders/product-options?search=` | up to 20 products (id, name, SKU, cost price, tracks expiry) |
| `POST /api/admin/purchase-orders`, `PUT /api/admin/purchase-orders/{id}` | create a draft, edit it (on a placed order only the expected date and notes change; the rest of the body is ignored) |
| `POST /api/admin/purchase-orders/{id}/order`, `/cancel`, `/close` | status changes; `409` with a sentence when the order's status does not allow it |
| `POST /api/admin/purchase-orders/{id}/receipts` | `{ lines: [{ lineId, quantity, lotNumber?, expiryDate? }] }`; errors keyed `lines`, `lines[i].lineId`, `.quantity`, `.lotNumber`, `.expiryDate` (`i` is the position in the body) |

**Demo data** (`Seed__DemoData=true`) adds two suppliers (Metro Pharma Distributors and CareMove Medical Supply) and one **Ordered** order with Metro for 300 Vitamin C and 200 Ibuprofen. Demo data is only seeded into an empty database (one with no products), so an existing database does not get them.

**Upgrading:** one migration (`AddPurchasing`) creates the supplier and order tables, the order number sequence and `StockMovements.PurchaseOrderLineId`, and gives **Owner** and **Staff** the `purchasing` permission, once. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

## Audit log

An append-only record of who did what and when, with the before and after values of a change, and one **Audit log** page to read it (`/admin/audit`, permission `audit`, last item of the menu). It answers "who changed this price?", "who gave Staff access to Reports?" and "who reset this password?". **Owner and SuperAdmin** hold the module by default; the SuperAdmin can grant it to any other role on the Roles page (it is not SuperAdmin-only; SuperAdmin's own access stays locked on). The page and the API are read-only.

**What is recorded.** Every write action of a signed-in person, one entry each (the summary wording is exactly what the page shows):

| Area | Entry | Summary |
|---|---|---|
| Sales | `sale.recorded`, `sale.voided`, `sale.payment_changed`, `cash.counted`, `cash.recounted` | `Recorded a sale of ₱1,234.50 to {customer}`, `Voided the sale to {customer}: {reason}`. Without an inquiry: `Recorded a walk-in sale of ₱1,234.50` (or `phone`, `chat`, or just `a sale`), with ` to {name}` when there is one, and `Voided a walk-in sale of ₱1,234.50: {reason}` without a name. `Changed the payment of the sale to {customer} from Maya to GCash`, or `Changed the payment reference of ...` when only that changed; `Counted ₱1,080.00 cash: short by ₱20.00` (or `over by`, `matches`); `Counted the cash again: ₱1,100.00 cash, matches` (one change per figure that changed, so earlier attempts stay visible) |
| Stock | `stock.moved` (a manual stock movement, and each line of a purchase order receipt; the movements a sale or a void creates are covered by the sale's entry) | `{Reason}: {signed quantity} × {product}`, e.g. `Received: +20 × Vitamin C`, `Expired: -3 × Vitamin C`; one change, `Stock on hand`. For a product that tracks expiry the summary also names the lot, e.g. `Received: +20 × Vitamin C (lot VC-2301)` |
| Stock | `batch.updated` | `Edited batch {lot} of {product}`; changes `Lot number` and `Expiry date` (before and after) |
| Purchasing | `supplier.created`, `supplier.updated`, `purchase_order.created`, `purchase_order.updated`, `purchase_order.ordered`, `purchase_order.cancelled`, `purchase_order.closed_short`, `purchase_order.received` | `Added supplier {name}`, `Edited supplier {name}`, `Created purchase order PO-0001 for {supplier}`, `Edited purchase order PO-0001`, `Marked purchase order PO-0001 as ordered`, `Cancelled purchase order PO-0001`, `Closed purchase order PO-0001 short`, `Received {n} units of purchase order PO-0001` (one change per line received, and per cost price changed) |
| Products | `product.created`, `product.updated`, `product.photo_uploaded`, `product.photo_removed`, `category.created` | `Created product {name}`, `Edited product {name}` (one change per changed field), `Added a photo to {name}` or `Replaced the photo of {name}`, `Removed the photo of {name}`, `Created category {name}` |
| Users | `user.created`, `user.updated`, `user.password_reset`, `user.unlocked` | `Created account {username} ({role})`, `Edited account {username}` (changes: Full name, Role, Active), `Reset the password of {username}`, `Unlocked account {username}` (only when the account was locked: unlocking one that is not locked changes nothing and records nothing) |
| Roles | `role.created`, `role.deleted`, `role.access_changed` | `Created role {name}`, `Deleted role {name}`, `Changed access for {role}` (one entry per role whose access changed, one change per module with `Allowed` or `Not allowed`) |
| Settings | `setting.created`, `setting.updated` | `Added setting {name}`, `Changed setting {name}` (one entry per setting whose value changed; change `Value`) |
| Inquiries | `inquiry.status_changed`, `inquiry.followup_set`, `inquiry.followup_cleared`, `inquiry.note_added` | `Marked {customer}'s inquiry as {status}` (a bulk change is one entry: `Marked {n} inquiries as {status}: {names}`, or `Marked 1 inquiry as {status}: {name}` when only one changed, the first 10 names and then `and {k} more`), `Set a follow-up for {customer} on {Mon, Dec 21}`, `Cleared the follow-up for {customer}`, `Added a note to {customer}'s inquiry` |
| Sign in | `auth.login`, `auth.login_failed`, `auth.locked_out` | `Signed in`, `Failed sign-in for "{username}"` (also an unknown or inactive account), `Account locked after failed sign-ins: "{username}"` |

An entry holds the time (stored in UTC), the person (id and name, copied when it is written; none for a failed sign-in: its person is never the signed-in caller, even when the request carries someone's bearer token, so an Owner who mistypes another account's password does not appear as the person; the page shows `Unknown ("{username}")`), the area, the action code, the summary, the target (type, id and a label such as the product or customer name) and the changes (field, before, after; each value at most 500 characters). Sign-in entries also keep the **username that was typed** (trimmed, at most 100 characters) and the client IP address. `auth.locked_out` is recorded on every attempt against a locked account, even one made with the right password (so a locked account that keeps being tried fills the log with one entry per attempt). Text longer than a column allows is cut, never refused.

**Who should hold it.** The Audit log permission reveals activity that other modules restrict: account names and roles, the usernames typed at the sign-in page, client IP addresses and the before and after values of settings. Grant it only to people who may see all of that. Behind a reverse proxy the recorded IP address is the proxy's own unless `ForwardedHeaders:Enabled` is set (environment variable `ForwardedHeaders__Enabled=true`; see the table of environment variables above).

**Not recorded.** Reads and page views; a customer submitting an inquiry from the shop (no signed-in person; the one exemption below); an edit that changes nothing (a product, account or follow-up saved as it was, a status set to the value it already has, a settings save that only edits remarks); closing an inquiry's follow-up as a side effect (the status entry covers it).

**Never stored.** Passwords, password hashes, tokens and security stamps. A password reset records who reset whose password and nothing else, and a failed sign-in stores the username that was typed, never the password. A note's text is not copied (it lives on the inquiry). **Exception to know about:** a custom (free-text) system setting has its value shown before and after in clear text, so **never keep a secret in a custom setting**.

**Retention.** Entries are never edited or deleted: no route, use case or screen does it, and there is no purge, so the table grows for as long as the system runs (failed sign-ins are bounded per source by the login rate limit). There is **no backfill**: the log starts empty when the feature is installed, and older stock movements, sales and notes keep their own records.

**How an entry is saved.** Actions that save through the database context (sales, stock, products, categories, settings, inquiries, role access) add the entry to the same unit of work, so the change and its entry are committed together or not at all, and a refused or failed action leaves no entry. Account and role-store actions (create, edit, reset, unlock, role create and delete) are saved by ASP.NET Identity itself, so their entry is saved right afterwards; if that second save fails the error is logged and the change stands (the person is not told it failed). The same holds for sign-ins: a failed audit save is logged and sign-in stays available.

**The page.** Filters: **From** and **To** (the app's calendar, which floats under the field; a small **×** button beside a chosen day clears it), **Role**, **User**, **Area** and a search box (summary, target label or user name, case-insensitive). **Role** comes first and **User** lists everyone who appears in the log; each has an "All" choice and they narrow each other: choosing a role leaves only the users who hold it, and choosing a user leaves only that user's role in the Role list. The role is the one the account holds **now** (an entry does not keep the role it was made under, so someone who was Staff and is now Owner shows under Owner for all their entries); failed sign-ins have no account, so a role filter leaves them out. Entries are a table (Audited On, Area, Details, By; each header sorts), newest first, 25 to a page with Previous and Next. The area is a badge (`Sign in` for the sign-in area) and the person an unknown account shows as `Unknown`, with the username tried for a failed sign-in. An entry with changes or sign-in details has a **Details** button (an ellipsis icon, `⋯`, at the end of the row) that opens a row under it (an accordion) with the Field, Before and After table (and, for sign-ins, the Username and IP address). Empty result: "No entries match." On a phone each entry is a card. There is no button on the page that changes anything. **Times** are shown in the viewer's own time zone, while the **From** and **To** days are **Philippine calendar days** (inclusive): near midnight an entry can appear under a different day than its displayed time suggests when the viewer is outside the Philippines.

| Method and path | Needs | What it does |
|---|---|---|
| `GET /api/admin/audit` | `audit` | `{ items, total, page, pageSize }`, newest first (time, then id). Query: `from`, `to` (`yyyy-MM-dd`, Philippine days, both inclusive), `actorId`, `role` (a stored role name, any case: only entries by accounts that hold it now), `area` (one of `Sales`, `Stock`, `Purchasing`, `Products`, `Users`, `Roles`, `Settings`, `Inquiries`, `SignIn`; any case), `search`, `sort` and `dir` (see [Sorting lists](#sorting-lists)), `page` (default 1), `pageSize` (default 25, 1 to 100). 400 keyed `from` or `to` ("Date is invalid."), `role` ("Role is invalid.") and `area` ("Area is invalid.") |
| `GET /api/admin/audit/filters` | `audit` | `{ actors: [{ id, name }], areas: [...] }`: the accounts that appear in the log (by name, under the name of their latest entry) and the fixed list of areas |

An item is `{ id, at, actorId, actorName, area, action, summary, targetType, targetId, targetLabel, changes: [{ field, before, after }], username, ipAddress }`. The group has no POST, PUT or DELETE.

**Guard tests.** A future write action cannot forget the log: `AuditGuardTests` (Architecture tests) fails unless every use case that writes takes `IAuditLog`, and `AuditWriteRouteGuardTests` (Api tests) lists every non-GET route and fails when a route is added or removed without the list being edited. The exemptions are the public inquiry submission (`SubmitInquiry`, `POST /api/inquiries`), which has no signed-in actor, and marking notifications read (`MarkNotificationsRead` and `MarkAllNotificationsRead`, `POST /api/notifications/read` and `/read-all`), which is personal screen state; each further exemption needs a written reason.

**Known limitations.**

- There is no export, archive or purge of the log (by design); only the page and the read-only API show it.
- Custom settings are shown in clear text (see above).

**Upgrading:** one migration (`AddAuditLog`) creates the `AuditEntries` table (with its indexes) and grants `audit` to **Owner**, once (SuperAdmin holds every permission in code; Staff, Investor and custom roles do not get it: grant it on the Roles page). Nothing else is seeded and the log starts empty. Run the API as usual (migrations apply on startup in development), or `dotnet ef database update` for another database.

## Layout

Back end (Clean Architecture, `backend/src`): `MedicalDepot.Domain` (entities, registries, no dependencies) ← `MedicalDepot.Application` (use cases per feature + ports) ← `MedicalDepot.Infrastructure` (EF Core/PostgreSQL, Identity, JWT, caches, seeders, migrations) and `MedicalDepot.Api` (thin minimal-API endpoints + composition root). Tests in `backend/tests`: `Api.Tests` (integration), `Application.Tests` (unit), `Architecture.Tests` (dependency rules). See [docs/architecture/backend.md](docs/architecture/backend.md).

Front end (vertical slices, `frontend/src`): `app/` (routes, providers, layouts), `features/<slice>` (auth, catalog, inquiry-cart, inquiries, sales, products, purchasing, notifications, dashboard, reports, users, settings, roles, audit), `shared/` (api client, components, lib, test helpers, styles). See [docs/architecture/frontend.md](docs/architecture/frontend.md).
