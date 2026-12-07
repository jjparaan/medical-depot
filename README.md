# Medical Depot

Mobile-first web app for a pharmacy and medical-equipment business: a public catalogue with inquiries for consumers, and role-based tools (products, stock, inquiries, dashboard) for staff, the owner and investors.

- Design: `docs/superpowers/specs/2026-12-04-medical-depot-design.md`
- Phase 1 plan: `docs/superpowers/plans/2026-12-04-phase1-foundation-catalog-inventory.md`

## Prerequisites

- .NET 10 SDK
- Node.js 20.18+ (Vite 6) — Node 22 LTS recommended
- PostgreSQL 17 on `localhost:5432` (user `postgres`, password `postgres`), or `docker compose up -d db`

## Run it locally

```powershell
# 1. API (creates and migrates the medical_depot database, seeds roles, the owner and demo data)
dotnet run --project backend/src/MedicalDepot.Api        # http://localhost:5080

# 2. Web app (proxies /api to the API)
cd frontend
npm install
npm run dev                                              # http://localhost:5173
```

Development owner login: username `owner` / password `Owner#12345` (usernames are not case sensitive) (development settings only). Sign in at `/admin/login`, then add staff and investor accounts under **Users**.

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
| `Database__MigrateOnStartup` | `true` to apply EF migrations at startup (otherwise run `dotnet ef database update`) |
| `RateLimiting__InquiriesPerMinute` | Only the first value of the **inquiry_max_per_minute_per_visitor** system setting (default 10, clamped to 1-1000): used when that setting is first created; afterwards the System Config value wins |
| `RateLimiting__LoginPerMinute` | `POST /api/auth/login` attempts per client IP per minute (default 10); extra attempts get `429` |
| `ForwardedHeaders__Enabled` | `true` to trust `X-Forwarded-For` / `X-Forwarded-Proto` from the reverse proxy (default `false`) |

Notes:

- **Reverse proxy.** Serve the built SPA (`frontend/dist`) and the API from the same origin (proxy `/api` to the API) so no CORS configuration is needed. The proxy must also fall back to `index.html` for unknown non-`/api` paths, so deep links such as `/admin/products/{id}` work.
- **TLS.** The API does not redirect to HTTPS or send HSTS. Terminate TLS at the proxy, redirect HTTP to HTTPS and send `Strict-Transport-Security` there: passwords and bearer tokens travel in every request.
- **Client IPs and rate limiting.** The inquiry and login limiters are per client IP. Behind a proxy every request otherwise appears to come from the proxy, so all visitors would share one bucket. Set `ForwardedHeaders__Enabled=true` so the real address is read from `X-Forwarded-For`. This clears the trusted-proxy lists, so enable it **only** when the API is reachable exclusively through your proxy (otherwise a client could spoof its own address). Only the last address in `X-Forwarded-For` (the one your proxy added) is used.
- **Login lockout.** An account locks for 5 minutes after 5 failed passwords. The login limiter slows repeated guessing (and repeated lock-outs) from one address; it cannot stop a distributed attacker.
- **Product links.** A product's public URL slug is generated from its name only (`paracetamol-500mg`, then `paracetamol-500mg-2` for a duplicate name) and never changes, so the SKU, which is internal, never appears publicly. Image URLs must be `https`.
- **Inquiry statuses** can be moved freely (New, Contacted, Closed, and back), so a closed inquiry can be reopened.
- **After first boot** remove `Seed__OwnerPassword` from the environment: it is only used to create the first owner. (This phase has no screen for changing a password or disabling a user.)
- Never enable `Seed__DemoData` in production.

## System Config

An **Owner-only** page (`/admin/system-config`) lists the system's tunable settings (Name, Value, Remarks, Modified On). The owner edits Value and Remarks in place on as many rows as needed and saves them together (one request, all-or-nothing), or adds a setting with **Add setting**. Name is fixed once created, and **there is no delete by design**: settings can be edited but never removed. Staff and investors cannot see or call it (`/api/admin/settings` returns 403).

**Built-in settings** are created at startup if missing (an existing value is never overwritten) and are read by the code. A value must be a number in the range shown; otherwise the save is rejected with a message that states the range.

| Setting | Default | Allowed | Affects |
|---|---|---|---|
| `inquiry_max_quantity_per_line` | 999 | whole number 1-999 | Most units of one product on a single inquiry (the server rejects more; the shop's quantity box still stops at 999) |
| `inquiry_max_per_minute_per_visitor` | 10 | whole number 1-1000 | Inquiries one visitor (IP address) may send per minute |
| `dashboard_low_stock_list_size` | 10 | whole number 1-100 | Rows in the dashboard's low-stock list (the low-stock count is unaffected) |
| `shop_page_size` | 12 | whole number 1-48 | Products per page in the public shop when the client does not ask for a size (the app never does). The shop shows at most 48 per page |
| `admin_products_page_size` | 20 | whole number 1-100 | Products per page in the admin Products list when the client does not ask for a size |
| `stock_history_rows` | 200 | whole number 1-1000 | Recent stock movements shown per product |
| `product_max_retail_price` | 10000000 | number 1-1,000,000,000 | Highest retail **and** cost price (PHP) accepted when saving a product |

**Naming.** Setting names are lowercase snake_case grouped by an area prefix (`shop_`, `admin_`, `inquiry_`, ...). A new name is trimmed and lower-cased by the server (so `Shop_Foo` is stored as `shop_foo`), then must match `^[a-z][a-z0-9_]*$` and be at most 100 characters; names are unique regardless of case.

**Custom settings** (any other valid name; an older leftover row such as `Catalog.DefaultPageSize` keeps its name and is just a custom setting that can be ignored) are free text and **only stored**: nothing reads them yet.

Notes:

- **Cache.** Settings are read from an in-memory cache loaded at startup and refreshed after every successful save, so changes take effect immediately on the instance that handled the save. The cache is **process-local**: with more than one API instance the others keep the old values until they restart (or save a setting themselves).
- **Rate limit.** The inquiry limit is read on every request, but a visitor's counter is created on their first request and keeps its limit until it goes idle, so a new limit applies to new visitors and after a quiet minute. `RateLimiting__InquiriesPerMinute` only supplies the setting's first value; the login limit (`RateLimiting__LoginPerMinute`), lockout, JWT and password policy are not part of System Config.
- An invalid or missing stored value never breaks the app: the built-in default is used.
- `ModifiedOn` only moves for rows whose value or remarks really changed.
- **API note.** `PUT /api/admin/settings` takes `{ "items": [{ "id", "value", "remarks" }] }` and replaces both fields of every item it contains: an item that leaves out `remarks` (or sends it blank) **clears** the remarks. The web page always sends both. A malformed or unknown `id` is reported on `items[i].id`.
- **Upgrading.** This version adds the `AddSystemSettings` migration (the `SystemSettings` table) and the `RenameSettingsToSnakeCase` migration, which renames the seven built-in rows in place from the old dotted names (e.g. `Shop.PageSize` to `shop_page_size`), keeping their values, remarks and modified time (custom rows are untouched). Apply them before the API starts: set `Database__MigrateOnStartup=true` or run `dotnet ef database update`; otherwise startup fails when it seeds the built-in settings.

## Layout

`backend/src/MedicalDepot.Api` — feature folders (Auth, Users, Settings, Catalog, Inventory, Inquiries, Dashboard). `backend/tests` — xUnit integration tests. `frontend/src` — React app (`api`, `auth`, `inquiry`, `components`, `pages/public`, `pages/admin`).
