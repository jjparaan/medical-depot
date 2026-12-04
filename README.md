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

Development owner login: `owner@medicaldepot.local` / `Owner#12345` (development settings only). Sign in at `/admin/login`, then add staff and investor accounts under **Users**.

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
| `Seed__OwnerEmail`, `Seed__OwnerPassword` | Creates the first owner on startup if missing |
| `Database__MigrateOnStartup` | `true` to apply EF migrations at startup (otherwise run `dotnet ef database update`) |
| `RateLimiting__InquiriesPerMinute` | Public inquiry submissions per client IP per minute (default 10) |

Notes: serve the built SPA (`frontend/dist`) and the API from the same origin (reverse proxy `/api` to the API) so no CORS configuration is needed. Behind a reverse proxy, enable forwarded headers so the rate limiter sees real client IPs. Never enable `Seed__DemoData` in production.

## Layout

`backend/src/MedicalDepot.Api` — feature folders (Auth, Users, Catalog, Inventory, Inquiries, Dashboard). `backend/tests` — xUnit integration tests. `frontend/src` — React app (`api`, `auth`, `inquiry`, `components`, `pages/public`, `pages/admin`).
