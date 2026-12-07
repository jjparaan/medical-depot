# Medical Depot — Product Design Spec

**Date:** 2026-12-04
**Status:** Draft (phase 1 decisions confirmed with the owner; later phases are directional)
**Amendment 2026-12-07:** sign-in changed from email to a case-insensitive username; accounts no longer have an email address.
**Amendment 2026-12-07 (2):** added an Owner-only System Config module (sections 3.2-3.5): tunable settings stored in the database, with built-in settings the code reads at runtime.
**Amendment 2026-12-07 (3):** setting names are lowercase snake_case grouped by area prefix (e.g. `shop_page_size`); the server lower-cases a new name and requires `^[a-z][a-z0-9_]*$`. The seven built-ins were renamed in place from their dotted names by a migration.
**Amendment 2026-12-07 (4):** navigation position is fixed per area: the public site keeps a top bar; the admin area always uses a left sidebar for every role (a slide-in drawer opened by a Menu button on narrow screens). The public site's last nav link reads "Back to admin" instead of "Sign in" when a user is signed in.
**Amendment 2026-12-07 (5):** added a `SuperAdmin` role and permission-based access control (sections 3.2-3.5): access is granted per module through permissions stored per role, and a superadmin-only Roles module edits them. The Owner no longer has System Config.
**Amendment 2026-12-07 (6):** System Config and Roles are reserved for SuperAdmin and cannot be granted to any other role; permission changes are also reloaded by a periodic background refresh (default every 30 s), so a failed post-write refresh or another instance's change takes effect within that interval.

## 1. Vision

A responsive web app (works well on phones) for a business that sells pharmacy products and hospital/medical equipment. One codebase serves four audiences:

| Audience | What they need |
|---|---|
| **Consumers** (public, no login) | Browse and search products, see price and availability, send an inquiry/reservation request |
| **Internal staff** | Maintain product records, record stock movements, handle consumer inquiries |
| **Business owner** | Everything staff can do, plus manage users and see financial dashboards |
| **Investors** (read-only login) | Dashboards and reports on inventory value, stock health and demand |

## 2. Roadmap (each phase gets its own plan)

| Phase | Theme | Highlights |
|---|---|---|
| **1** | Foundation, catalog, inventory | Auth + roles, public catalog, inquiry flow, staff product/stock management, owner/investor dashboard |
| 2 | Pharmacy-grade inventory | Batches/lots with expiry dates and near-expiry alerts, suppliers, purchase orders and receiving, barcode scan lookup, image upload |
| 3 | Sales records & reports | Walk-in sales entry (POS-lite), receipts, statutory senior/PWD discount handling, daily sales report, CSV/PDF export, audit log |
| 4 | Online ordering | Cart-to-order, payment gateway, delivery/pickup, order tracking, SMS/email notifications, prescription upload and pharmacist verification |
| 5 | Investor & multi-branch | Branch/warehouse model, investor reports pack, margin and turnover analytics, scheduled report emails |
| 6 | Reach & polish | PWA/installable, customer accounts and order history, loyalty, back-in-stock alerts |

### Suggested features by audience (beyond the original ask)

- **Consumers:** category browsing, search, "Rx required" labelling, inquiry list, back-in-stock alerts, saved list, store hours/contact/map, order tracking (phase 4).
- **Staff:** low-stock and expiry worklists, stock adjustment with reasons, inquiry inbox, barcode scanning, purchase receiving.
- **Owner:** user management, audit trail, margin reports, supplier performance, branch comparison.
- **Investors:** inventory value (cost/retail), stock turnover, top movers, dead stock, monthly trend snapshots.

## 3. Phase 1 scope (this spec's binding part)

### 3.1 Decisions

- **Stack:** React + TypeScript (Vite) front end; ASP.NET Core on **.NET 10** (minimal APIs) back end; **PostgreSQL** via EF Core.
- **Region:** Philippines — currency **PHP**, displayed prices are VAT-inclusive retail prices. VAT breakdown, statutory discounts and FDA/DOH compliance workflows are out of scope for phase 1 (see §6).
- **Buying model:** **inquiry/reservation only.** No payment capture, no checkout. Consumers submit a list of products with their contact details; staff follow up.
- **Mobile first:** layouts are designed for 320 px wide screens and scale up.

### 3.2 Roles

`SuperAdmin`, `Owner`, `Staff`, `Investor`. Public visitors are anonymous. Access is granted by **permissions**, where a permission is a module (it opens the module's screens and its API, read and write): `dashboard`, `products` (products, categories, stock), `inquiries`, `users`, `system_config`, `roles`. A user holds the permissions of all their roles, judged live on every request. The matrix below shows the **default grants**; **SuperAdmin is computed (every permission, including future ones), never stored and not editable**.

| Capability (permission) | Anonymous | Staff | Investor | Owner | SuperAdmin |
|---|---|---|---|---|---|
| Browse published catalog, submit inquiry | ✔ | ✔ | ✔ | ✔ | ✔ |
| Manage categories, products, stock movements (`products`) | | ✔ | | ✔ | ✔ |
| View and update inquiries (`inquiries`) | | ✔ | | ✔ | ✔ |
| View dashboard, includes cost-based values (`dashboard`) | | | ✔ | ✔ | ✔ |
| Create and list users (`users`) | | | | ✔ | ✔ |
| Manage system settings (`system_config`) | | | | | ✔ |
| Edit which modules each role can open (`roles`) | | | | | ✔ |

System Config and Roles are **reserved for SuperAdmin**: no other role can hold them (the API refuses to grant them and ignores a stored grant), so the editable matrix covers dashboard, products, inquiries and users only, and SuperAdmin itself cannot be changed. The Users list hides SuperAdmin accounts from anyone who is not a SuperAdmin.

### 3.3 Domain model

- **Category** — name, slug.
- **Product** — SKU (unique, stored upper-case), name, slug, generic name, manufacturer, description, category, type (`Pharmacy` | `MedicalEquipment`), retail price, **cost price (never exposed publicly)**, `IsPrescriptionOnly` (pharmacy only), `IsPublished`, image URL, reorder level.
- **StockMovement** — append-only ledger: signed quantity, reason (`Received`, `Sold`, `Adjustment`, `Damaged`, `Expired`, `Returned`), note, created-by, timestamp. **Stock on hand = sum of movements** and may never go below zero.
- **Inquiry / InquiryItem** — customer name, phone (required), email (optional), message, status (`New` → `Contacted` → `Closed`), line items snapshotting product name and Rx flag.
- **SystemSetting** — name (lowercase snake_case, unique, fixed once created), value (text, required), remarks, modified-on. Built-in settings (inquiry quantity cap and rate limit, dashboard low-stock list size, shop and admin page sizes, stock history rows, maximum product price) are created at startup if missing, have a default and an allowed range, and are read by the code at runtime through an in-memory cache. Other settings are stored for future use only. Settings are never deleted.
- **RolePermission** — role name and permission key (composite key). Holds the grants of Owner, Staff and Investor (never `roles` or `system_config`, which are SuperAdmin-only); the `AddRolePermissions` migration inserts the defaults of section 3.2 once and the seeder never re-adds a grant, so a role emptied by the superadmin stays empty. SuperAdmin has no rows. Grants are read from an in-memory cache refreshed after every successful write.
- **AppUser** (ASP.NET Core Identity) — username, full name, role. Staff sign in with their username (not case sensitive; letters, digits and `- . _ @ +`). Accounts have no email address.

### 3.4 API surface

Public: `GET /api/catalog/categories`, `GET /api/catalog/products`, `GET /api/catalog/products/{slug}`, `POST /api/inquiries` (rate limited).
Auth: `POST /api/auth/login`, `GET /api/auth/me` (both return the caller's `permissions`, computed live).
Each admin route requires a permission (401 when anonymous, 403 without it): `products` for `/api/admin/categories`, `/api/admin/products` and `/api/admin/products/{id}/stock-movements`; `inquiries` for `/api/admin/inquiries`; `dashboard` for `GET /api/admin/dashboard/summary`; `users` for `/api/admin/users`.
`system_config` (SuperAdmin by default): `/api/admin/settings` (`GET` list, `POST` create, `PUT` atomic bulk update of value and remarks; no `DELETE`). `roles` (SuperAdmin by default): `GET /api/admin/roles` (the permission registry and the four roles with their grants and user counts) and `PUT /api/admin/roles` (atomic bulk replace of the grants of the listed roles; errors keyed `roles[i].name` / `roles[i].permissions`; SuperAdmin cannot be edited; oles and system_config cannot be granted to any other role; no create or delete).

### 3.5 Front-end surface

Public: catalog (search, category and type filters, pagination), product detail, inquiry cart and submit form.
Admin: login, dashboard, products (list, create/edit, stock panel), inquiries inbox, users, System Config (`system_config`: edit settings in a table, add a setting in a dialog), Roles (`roles`: an access matrix of modules by role, or one card per role on narrow screens; Save and Discard), and a no-access page for a user whose roles hold no module. Menus and route guards follow the permissions returned by `/api/auth/me`, not role names.

## 4. Non-functional requirements

- Responsive from 320 px; touch targets at least 44 px; keyboard-accessible forms with visible labels and error text.
- Cost price and exact stock quantities are never returned by public endpoints (public sees only `inStock`).
- Passwords handled by ASP.NET Core Identity; JWT bearer tokens; account lockout after 5 failures.
- Public write endpoint (`POST /api/inquiries`) is rate limited per client IP.
- Automated tests for every endpoint (xUnit + real PostgreSQL) and every page (Vitest + Testing Library).

## 5. Out of scope for phase 1

Payments, checkout, order fulfilment, batches/expiry, suppliers and purchase orders, image upload, notifications (SMS/email), password reset (accounts have no email address), multi-branch, PWA, CSV/PDF export, audit log.

## 6. Compliance note

Selling prescription medicines and medical devices in the Philippines involves FDA licensing and pharmacist requirements. Phase 1 only labels items as prescription-only and reminds consumers a prescription is needed; it does not verify prescriptions or sell online. Confirm legal requirements with a qualified adviser before phase 4.
