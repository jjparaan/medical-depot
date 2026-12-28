# Medical Depot: handoff

State of the project on **2026-12-28**. It describes the code at commit `1a77651` on `master`. This page says where things stand and what is left. How each feature behaves is in the [README](../README.md); this page links to it and does not repeat it.

## 1. Where it stands

- Medical Depot is a web app for a pharmacy and medical-equipment business in the Philippines: a public catalogue where customers send inquiries, and an admin area for stock, purchasing, sales, reports and accounts.
- It runs on a developer's computer only. **It has not been deployed.**
- All finished work is merged into `master` and pushed to `origin` (`https://github.com/jjparaan/medical-depot.git`). No branch holds unmerged work. The feature and fix branches that still exist locally are already in `master`.
- No feature is in progress. The next one has not been chosen (section 8).

## 2. Run it

Install the .NET 10 SDK, Node.js 20.18 or newer, and PostgreSQL 17, then follow [Run it locally](../README.md#run-it-locally). The development sign-ins are listed there.

| Part | Address |
|---|---|
| Web app | `http://localhost:5173` (admin: `/admin/login`) |
| API | `http://localhost:5080` (check: `/api/health`) |

- In development the API creates the database and applies migrations when it starts. There are 20 migrations.
- **Stop the API before building or testing the back end.** On Windows the running API locks its own files and the build fails with "file is locked by MedicalDepot.Api".
- Demo data is off. It is added only when `Seed__DemoData=true` and the database has no products.

## 3. What is built

The last column lists the built-in roles that have the module by default. SuperAdmin always has every module.

| Module | What it covers | Details | Roles besides SuperAdmin |
|---|---|---|---|
| Public shop | Catalogue, product pages with a photo, inquiry list and submission | [Test plan 2.1 and 2.2](testing/phase1-manual-test-plan.md) | No sign-in |
| Dashboard | Stock, inquiry and expiry figures; sales figures for those who also have Sales | [Sales](../README.md#sales), [Batches](../README.md#batches-and-expiry) | Owner, Investor |
| Products | Products, categories, stock movements, lots with expiry dates, one photo each | [Batches and expiry](../README.md#batches-and-expiry) | Owner, Staff |
| Purchasing | Suppliers, purchase orders, receiving into stock | [Suppliers and purchase orders](../README.md#suppliers-and-purchase-orders) | Owner, Staff |
| Inquiries | Inbox, notes, follow-up dates, Mark as sold | [Inquiry follow-up](../README.md#inquiry-follow-up) | Owner, Staff |
| Record sales | New sale, today's sales, senior/PWD discount, printed slip, payment method, cash count | [Sales](../README.md#sales), [Payments and cash count](../README.md#payments-and-cash-count) | Owner, Staff |
| Sales | Sales of earlier days (together with Record sales), voiding, payment corrections, revenue and profit | [Sales](../README.md#sales) | Owner |
| Reports | Four inquiry and stock reports; Daily sales for those who also have Sales. CSV export; Daily sales also prints or saves as PDF | [Reports](../README.md#reports) | Owner, Investor |
| Users | Accounts, password resets, deactivation | [Managing users](../README.md#managing-users) | Owner |
| System Config | 16 built-in settings | [System Config](../README.md#system-config) | None |
| Roles | Module access per role, custom roles | [Roles & access](../README.md#roles--access-rbac) | None |
| Audit log | Who changed what, and when | [Audit log](../README.md#audit-log) | Owner |

The notification bell shows new inquiries, follow-ups, low stock and expiring lots to anyone with Products or Inquiries, each person seeing only the kinds their modules cover.

## 4. How the code is organised

| Side | Stack | Structure |
|---|---|---|
| Back end (`backend/`) | ASP.NET Core on .NET 10, EF Core, PostgreSQL | Clean Architecture, four projects: [backend.md](architecture/backend.md) |
| Front end (`frontend/`) | React 19, TypeScript, Vite, TanStack Query | One folder per feature: [frontend.md](architecture/frontend.md) |

Both guides include the steps for adding a feature. Tests or lint stop you if you break these rules:

- Dependencies point inward, and endpoints only call use cases (`DependencyRuleTests`).
- Every use case that writes data records an audit entry (`AuditGuardTests`), and every route that is not a GET is listed in `AuditWriteRouteGuardTests`. Each test names its few exemptions.
- A front-end feature imports another only through its `index.ts`, and only if `SLICES` in `eslint.config.js` allows it.

These rules carry the business logic. Keep them when changing sales, stock or dates:

- **Stock on hand is the sum of stock movements.** Movements are never edited or deleted; a mistake is corrected with another movement.
- **A recorded sale keeps its own prices, costs and discount.** Later changes to a product or setting never alter it. To fix a sale, void it and record it again; only its payment can be corrected.
- **Lock order:** the inquiry or purchase order row first, then product rows by ascending id. The locks stop two sales from both taking the last unit, and the fixed order stops them from blocking each other for good.
- **Days are Philippine days (UTC+08:00).** Times are stored in UTC.
- **Sale and inquiry records never show cost prices.** The cost and profit of sales appear only on the dashboard and in the Daily sales report, and only for someone with the Sales module.
- **Permissions are checked on the server for every request**, not read from the sign-in token.

## 5. Checks on this commit

Run from 26 to 28 December 2026. The back end was built and tested from a fresh clone.

| Check | Run in | Command | Result |
|---|---|---|---|
| Front-end tests | `frontend/` | `npm test` | 1,044 pass |
| Types | `frontend/` | `npm run typecheck` | Clean |
| Lint | `frontend/` | `npm run lint` | 0 errors, 3 warnings (fast refresh) |
| Web app build | `frontend/` | `npm run build` | Succeeds, with a size warning (section 7) |
| Back-end build | repo root | `dotnet build backend/MedicalDepot.slnx` | 0 errors |
| Unit tests | repo root | `dotnet test backend/tests/MedicalDepot.Application.Tests` | 212 pass |
| Architecture tests | repo root | `dotnet test backend/tests/MedicalDepot.Architecture.Tests` | 21 pass |
| API tests (need PostgreSQL) | repo root | `dotnet test backend/tests/MedicalDepot.Api.Tests` | 877 tests: 874 passed, 3 hit database timeouts and passed when run again |

The API timeouts came from a slow, busy laptop, not from the code. On such a machine, run fewer tests at once: add `-- xUnit.MaxParallelThreads=3` to the API tests or `-- --maxWorkers=3` to `npm test`. If a test still times out, run it again on its own before looking for a fault.

There are no automated browser tests. Styling, printing and animation are checked by hand with the [manual test plan](testing/phase1-manual-test-plan.md). Its sign-off table is still blank: no full manual run has been recorded.

Not tested so far: a real printer (only print previews and PDFs), Firefox and Safari.

## 6. Before real use

**To build or set up**

1. **Hosting.** The repo has no deployment setup; `docker-compose.yml` only starts a PostgreSQL database for development. The required variables, HTTPS and proxy rules are in [Configuration (production)](../README.md#configuration-production).
2. **Backups.** There are none. Sales, stock and product photos are all in the one PostgreSQL database.
3. **Automatic checks.** Nothing runs the tests when code is pushed.
4. **Changing your own password.** There is no screen for it. On the Users page the Owner resets passwords for Staff, Investor and custom-role accounts, and the SuperAdmin can also reset an Owner's. Nobody can reset a SuperAdmin's password in the app.
5. **Run one copy of the API.** With several, a change in System Config reaches the others only when they restart or save a setting themselves, and each copy counts its request limits separately.

**For the business to decide or confirm**

1. **Senior/PWD discount:** have an accountant confirm the calculation and which products qualify. The discount stays off until `store_vat_registered` is set in System Config.
2. **Receipts:** the printed slip is not an official receipt. The store still issues its own BIR invoices.
3. **Online ordering (phase 4):** confirm the FDA and pharmacist requirements with a qualified adviser before designing it.

## 7. Known gaps

What the app deliberately does not do is listed in [Known limits](testing/phase1-manual-test-plan.md#3-known-limits-dont-log-as-bugs). These are the open technical points:

| Gap | Effect |
|---|---|
| `npm audit` reports 5 problems (2 critical, 2 high, 1 moderate), all in the test tools `vitest` and `jsdom` | None in the live app: `npm audit --omit=dev` reports 0. The fix is a major upgrade of both tools |
| The quantity, price and Cash received boxes on the sale forms accept letters | Wrong quantities and prices are refused with a message; Cash received is only an on-screen helper. The cash count boxes already block letters |
| Expired stock still counts as available in the shop until it is written off | A sale never takes from an expired lot, but the shop can show the product as in stock |
| Receiving a purchase order has no protection against being sent twice | If the connection drops, check the order's receiving history before trying again |
| Changing a report's period shows the loading shapes again | Cosmetic. Lists that filter, sort or page keep their rows while loading |
| The web app is one 574 KB script (168 KB compressed) | On a slow connection the first visit shows a blank page for a few seconds |
| In Windows high-contrast mode the chosen filter pill looks like the others | Affects only people who use that mode |
| `Sales.VoidedAt` has no index | No effect now; it could slow the cash figures once there are very many sales |

## 8. What could come next

The [original design](superpowers/specs/2026-12-04-medical-depot-design.md#2-roadmap-each-phase-gets-its-own-plan) sets out six phases:

| Phase | State |
|---|---|
| 1. Catalogue, inventory, accounts | Built |
| 2. Pharmacy inventory | Built, except **barcode scan lookup** |
| 3. Sales records and reports | Built |
| 4. Online ordering | Not started |
| 5. Investor reports and several branches | Not started |
| 6. Installable app, customer accounts, loyalty | Not started |

Two candidates have been put to the owner, who has not chosen yet:

- **Barcode scanning**, which completes phase 2.
- **Preparing to go live**: items 1 to 4 under "To build or set up" in section 6. Recommended first if the store will use the app soon.

## 9. How work is done here

1. Agree the design with the owner, then write it in `docs/superpowers/specs/` and the plan in `docs/superpowers/plans/`. Small fixes skip both.
2. Build on a `feature/…` or `fix/…` branch, with tests, and update the README, the architecture guides, the manual test plan and this page in the same branch wherever the change affects them.
3. Run every check in section 5. The owner then tries it in the app.
4. Merge into `master` with a merge commit and push, **only when the owner says so, each time**.

Specs and plans are records of what was agreed on their date, and their "Status" lines were not updated afterwards. For how the app works today, use the code and the README.
