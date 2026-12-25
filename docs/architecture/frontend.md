# Front end architecture

The web app (`frontend/`, React 19 + TypeScript + Vite, React Router, TanStack Query) is organised in **vertical slices**:
one folder per business capability, instead of one folder per kind of file (`pages/`, `components/`, `api/`, `types`).
To change what a capability does you open one folder; to understand what it depends on you read its imports.

## Layout

```
frontend/src/
  main.tsx                  entry point: providers + router + global CSS (the only file that mounts the app)
  app/                      composition only, no business logic
    App.tsx                 the route table
    AppProviders.tsx        QueryClient + the app-wide contexts (auth, inquiry cart)
    layouts/                AdminLayout, PublicLayout (navigation shells), AdminLoading (the admin shell while the sign-in is checked) and tests
    pages/                  app-level shells: NotFoundPage, AdminHome (redirect to the user's first module)
  features/
    auth/                   AuthContext, ProtectedRoute, access.ts (modules, permissions, default path),
                            LoginPage, NoAccessPage, ForbiddenPage, api.ts, types.ts (Me, Role, PermissionKey...)
    catalog/                public browse: CatalogPage, ProductDetailPage, ProductCard, api, types
    inquiry-cart/           public cart + submit: InquiryCartContext, InquiryPage, api, types
    inquiries/              staff inbox: InquiriesPage (status chips and the Follow-up due chip), InquiryRow (Mark as sold, Sold badge and
                            sale details), FollowUpControl, InquiryNotes, api, types
    sales/                  SalesPage, NewSalePage, SalePage, MarkSoldModal, SaleDetails, VoidSaleModal, SalesSummarySection (the dashboard cards),
                            PeriodChips, amounts.ts (reading and totalling typed amounts), labels.ts, api, types; senior/PWD discount: discount.ts
                            (the preview sum, the form's claim, the store-info query), DiscountFields, DiscountTotals, SaleClaim,
                            SaleSlip and PrintSlipButton (the slip is portalled to <body> only while printing; see global.css); payment:
                            payment.ts, PaymentFields, ChangePaymentModal; cash count: CashCountPage, CashCountForm, CashCountResult,
                            CashCountHistory, cashCount.ts
    products/               staff products: ProductsPage (URL-driven Expiry and Low stock filters), ProductFormPage (the Tracks expiry switch), StockPanel and BatchesTable (lots, receiving by lot, batch choice), PhotoSection and shrinkPhoto, api, types (+ categories, stock, batches)
    notifications/          NotificationBell (the top bar's bell and its panel of read and unread notifications), format, api, types
    dashboard/              DashboardPage (renders the sales cards, the Follow-ups due card and the expiry cards), ExpiryRow (a flagged lot, with a Write off that asks in a dialog), api, types
    purchasing/             OrdersPage, OrderFormPage, OrderPage (with ReceiveModal and EditDetailsModal), SuppliersPage, SupplierModal, api, types
    reports/                ReportsPage, RangeSelector, one component per report (TopInquiredReport, DemandVsStockReport,
                            InquiryVolumeReport, OpenInquiriesReport), DailySalesReport (DailySalesRange and DailySalesDay, salesCsv.ts,
                            PaymentsTable, BackToDays, PrintParts: the Print / Save as PDF button and the printed header; the print rules are in global.css),
                            csv.ts (Export CSV), api, types
    users/                  UsersPage, api, types
    settings/               SystemConfigPage, api, types
    roles/                  RolesPage (state, save, dialogs), RoleList, RoleDetail, roleHelpers, AddRoleModal, DeleteRoleModal, api, types
    audit/                  AuditLogPage (filters, paging, states), AuditFilters, AuditEntryRow (the Details table), areas.ts (the area names as shown), api (GET only), types
  shared/
    api/                    client.ts (fetch wrapper, ApiError, token store; a `Blob` body is sent as it is, anything else as JSON), types.ts (Paged, ProductType)
    components/             Field (with ToggleField), FilterBar (with TextFilter and SelectFilter), Loading, Modal, Pagination, ProductPicker, SortableHeader, SortSelect
    lib/                    format, formErrors, matches, newId, openFrom, scrollLock, sorting, useDebouncedSearch, useGlide, useMediaQuery, useSlow
    test/                   mockApi, render helpers, auth helpers, fixtures, vitest setup
    styles/                 global.css (imported once, from main.tsx)
```

Every slice contains its pages, components, hooks, API calls (`api.ts`), types (`types.ts`) and its **tests next to the
code they test** (`Foo.tsx` / `Foo.test.tsx`). Every slice has an `index.ts`: its **public API**.

## Dependency rules

```
        app   --->  features/*  (through index.ts only)  --->  shared
         |                                                       ^
         +-------------------------------------------------------+
```

| From | May import | May not import |
| --- | --- | --- |
| `shared/**` | other `shared/**` | `features/**`, `app/**` |
| `features/<x>` | its own files (relative `./y`), `shared/**`, and another slice **only through its `index.ts`** and only if `<x>` lists it in `SLICES` (`eslint.config.js`) | deep paths into another slice (`@/features/auth/access`), `app/**`, `../` relative paths |
| `app/**` | everything, slices only through `index.ts` | deep paths into a slice |

Why:

- **One capability, one folder.** Work on "stock" touches `features/products/` and nothing else; reviews and ownership follow
  the same boundary.
- **No hidden coupling.** A slice's `index.ts` is the contract. Anything not exported there can be refactored freely; anything
  exported is a deliberate dependency. Deep imports would turn every file into public API.
- **No cycles.** `SLICES` is an explicit allow-list of slice-to-slice dependencies (today: `catalog` -> `inquiry-cart`;
  `purchasing`, `reports`, `roles`, `sales`, `users` -> `auth`; `dashboard` -> `auth`, `products`, `sales`; `products` -> `catalog`; `reports` also -> `sales`; `inquiries` -> `sales`; `notifications` -> `auth`; `audit` -> nothing; see the table below). A new edge is a visible one-line change in review, and a cycle cannot appear
  by accident. When two slices would need each other, move the tiny shared piece to `shared/` or give one slice its own
  structural type (the cart declares `CartProduct` instead of importing the catalog's `CatalogProduct`, which would have made
  `catalog` <-> `inquiry-cart` a cycle).
- **`shared` stays at the bottom**, so it can be reused (and tested) without dragging features along.

The allowed slice-to-slice dependencies (`SLICES` in `eslint.config.js`; a slice not listed here depends on no other slice):

| Slice | May import (through `index.ts`) |
| --- | --- |
| `catalog` | `inquiry-cart` |
| `dashboard` | `auth`, `products`, `sales` |
| `inquiries` | `sales` |
| `notifications` | `auth` |
| `products` | `catalog` |
| `purchasing`, `roles`, `users` | `auth` |
| `reports` | `auth`, `sales` |
| `sales` | `auth` |
| `audit` | nothing (only `shared`) |

`sales` owns everything about recording, listing, voiding and totalling sales and exports its parts through `index.ts` (its four pages, `MarkSoldModal`, `SaleDetails`, `SalesSummarySection`, the labels including `paymentLabel` and `paymentLabels`, `CashCountResult` and `differenceLabel` for the Daily sales report, `storeInfoQuery` for the store name on a printed report, and the `Sale`, `CashCount` and `PaymentMethod` types). It reads `useAuth().can('sales')` from `auth` to decide what to show (`SaleDetails` shows **Void sale**, `SalesSummarySection` renders nothing without the permission). The `inquiries` page renders `MarkSoldModal` and `SaleDetails` on a row, and the dashboard renders `SalesSummarySection`, so neither needs to know how sales work; `sales` imports neither of them, so there is no cycle. The pages belong to the `record_sales` permission, which has two `modulePaths` entries in the **Sales** group: **Sales list** (`/admin/sales`) and **Cash count** (`/admin/sales/cash-count`, routed before `sales/:id`); `sales` itself has a row on the Roles page but no entry in `modulePaths`. The cash count's path sits under the list's, so `AdminNavList` takes the longest matching path as the current module and gives every other link `end`, which marks only one of them.

**The Sales pages.** `SalesPage` (`/admin/sales`) is a server-paged, server-sorted table; it shows the period chips and sends `period` only for a holder of `sales`, since the server gives everyone else today's sales. `NewSalePage` creates the sale's id once per form (`newId` in `shared/lib`, because `crypto.randomUUID` is missing on plain HTTP), so pressing **Record sale** again after a network error is safe. A failure that arrives after the form is gone becomes an error toast. The answer can therefore be a sale recorded earlier: `announce` says "Sale recorded." only when the sale is completed and equals what was sent, and warns otherwise. Errors keyed `lines[i]` are moved to the product sent at position i, so they stay with their row when another is removed. `SalePage` reuses `VoidSaleModal`; its **View inquiry** link passes the customer's name in the history state (`state={{ customer }}`), which `InquiriesPage` reads on arrival to search that customer under **All**. The name stays out of the address, and `sales` needs no edge to `inquiries`.

**Payment and cash count** live in `sales` and add no slice edge (`reports` already may import `sales`). `PaymentFields` (a radio group drawn as pills, then **Cash received** with the change, or **Reference number**) is shared by `NewSalePage`, `MarkSoldModal` and `ChangePaymentModal`; `payment.ts` holds the check, what is sent (`paymentClaim`, which leaves out cash received and a cash reference) and the change. `SalePage` shows **Change payment** to a holder of `sales` on a sale that is not voided. `CashCountPage` reads today's count under `['admin', 'sales', 'cash-count', 'today']`, so recording or voiding a sale makes it out of date; it picks form or result once from a fresh read, so a later refetch does not take away a form someone is typing in. A `409` on save refetches and shows the server's sentence, and a recount that meets a new day starts again empty. `CashCountForm` never receives an expected amount; `CashCountResult` shows the saved sum (also used by the report and by `CashCountHistory`, which is rendered only for `can('sales')` and pages and sorts on the server). `cashCount.ts` adds up the bills and words the result; `parseMoney` (`amounts.ts`) accepts a peso sign and thousands commas.

**Inquiry follow-up** picks its date with the shared `DatePicker` (`shared/components`): a themed month calendar in place of the browser's date popup, which CSS cannot style. It takes and returns `yyyy-MM-dd` strings, treats them as UTC so a day never shifts, and enforces `min`/`max` itself. It is the only themed date input; the expiry fields of the stock panel and the batch editor use the browser's own `type="date"` input (an expiry date can be years away, and the receive field sets `min` to today in Manila).

**Inquiry follow-up** lives entirely in `inquiries` (`FollowUpControl` and `InquiryNotes` on each row, the chip on the page) and adds no slice edge. `InquiriesPage` keeps the due filter as its own boolean next to the status (the page keeps the chosen status in state but ignores it while the chip is on, sending no `status` with `followUp=due`; choosing any status chip clears the boolean), sends `followUp=due` on both list queries and includes it in their query keys so they refetch. The chip follows `?followUp=due` through `useSearchParams` (see "Batches and expiry" below): it is read from the address on every render and written back with `replace` when the chip is toggled. The count (`adminInquiriesApi.followUpCount`) is a query under `['admin', 'inquiries', 'follow-up-count']`, so the page's existing `invalidateQueries({ queryKey: ['admin'] })` after a status change, sale, note or follow-up change refreshes it; a failed count only drops the number from the chip. The dashboard does not import `inquiries` (the `dashboard` -> `inquiries` edge would be new and is not needed): its **Follow-ups due** card links to the page by the route string `/admin/inquiries?followUp=due`, shown only when `useAuth().can('inquiries')` and the number is above 0. Dates are calendar days (`yyyy-MM-dd`) compared as strings; `shared/lib/format.ts` holds `todayInManila` (built from `Intl.DateTimeFormat` parts in `Asia/Manila`), `daysFromTodayInManila`, `formatDateOnly` and `followUpStatus`, so "today" is the Philippine day, as on the server.

**Purchasing** is its own slice. `OrderPage` shows the actions the order's status allows and, after any change, puts the returned order into its query and invalidates `['admin']` (stock, cost prices, **On order** and the bell may all have moved). `ReceiveModal` sends only the lines with a quantity above 0 and keeps server errors by line id, since `lines[i]` counts positions in what was sent; a message for a row or field that is no longer shown (expiry tracking switched off, or the line received meanwhile) is still shown. Because the API has no idempotency key, **Receive** is disabled (and guarded by a ref) while a receipt is being sent, and any failure re-reads the order. The product page's **On order: n** comes with the admin product (`onOrder`), so `products` does not import `purchasing`.

**The product photo** (`products`). `PhotoSection` is a card above the edit form and outside it, so picking a photo saves at once and leaves unsaved fields alone: the page passes it the latest read of the product, while the form keeps the one it started from. It shows `ProductImage` from `catalog` (the one new edge, `products` -> `catalog`; `catalog` depends only on `inquiry-cart`, so there is no cycle). `shrinkPhoto` redraws the picked file on a canvas (upright, at most 1,200 px on the long side, on white, JPEG under 1 MB, without the file's metadata) and throws `UnreadablePhoto` for a file the browser cannot open. An upload or removal invalidates `['admin']` and `['catalog']`.

**The notification bell** is its own slice, `notifications`, exported through `index.ts` as `NotificationBell` and rendered by `AdminLayout` (the `app` layer) in the top bar, next to the Menu button. `SLICES` lists it as `notifications: ['auth']`: it reads `useAuth().can` to show the bell only to a user who holds `products` or `inquiries`. It asks `GET /api/notifications` (`['admin', 'notifications']`, refetched every 60 seconds and when the window regains focus) and gets `{ items, unreadCount, totalCount }`; the badge is `unreadCount` (capped at "99+"; the button's accessible name "Notifications, {n} unread" carries the real number). Each item is one row: `format.ts` writes the sentence from the server's numbers (`notificationText`) and picks the link (`notificationLink`: the product page `/admin/products/{productId}`, `/admin/inquiries?status=New` for a new inquiry (clicking it also invalidates the `['admin', 'inquiries']` queries), or `/admin/inquiries?followUp=due` for a follow-up), so the slice still needs no edge to `products` or `inquiries`. Unread rows carry `bell__item--unread` (tint, bold text, dot) and a visually hidden "(unread)". Clicking a row and **Mark all as read** are mutations that first cancel the query and write the expected answer into the cache (`withRead`, `withAllRead`), so the row and the badge change before the server answers, and invalidate the key when the call settles, success or not. An empty list shows a slashed-eye icon and "No new notifications"; when `totalCount` is above the number of items the panel says "Showing the first {n} of {total}". The panel is a flex column whose list scrolls, so it never grows past the screen. Every mutation that changes stock, products, sales, inquiries, notes, follow-ups or batches invalidates `['admin']`, which covers the bell's key, and the System Config save invalidates `['admin', 'notifications']` by name (the `settings` slice may not import `notifications`), so a changed retention or expiry window shows at once.

**Batches and expiry** are spread over the `products`, `dashboard`, `notifications` and `inquiries` slices (the bell is described above) and rely on one slice edge, `dashboard` -> `products`:

- **The stock panel's batch UI** (`products`). `StockPanel` shows `BatchesTable` for a product whose `tracksExpiry` is true: a **Batches** table (Lot, Expires, On hand) from `GET /api/admin/products/{id}/batches` (`['admin', 'batches', id]`), soonest expiry first, with an **Expired** or **Expiring soon** badge on the date, an **Edit** button per row (inline Lot number and Expiry date, **Save** and **Cancel**; the server's messages appear next to the field) and a **Show empty batches** switch (empty lots are hidden by default, and the switch appears only when there is one). The movement form changes with the product: for **Received** it shows **Lot number** and **Expiry date** (a date input whose `min` is today in Manila), and for every other reason a **Batch** select (placeholder "Choose a batch"; each option is lot, expiry date and units on hand, with "(expired)" for an expired lot, since that is what gets written off; empty lots are offered only for movements that add stock, a return or an adjustment increase, so a returned unit can go back into a sold-out lot; the lot's expiry date is shown with `formatExpiryDate`). The history lists the lot of each movement ("- lot X"). The product form's **Tracks expiry (lot numbers and expiry dates)** switch starts on for a new Medicine and off for equipment (changing the type changes it for a new product only; an existing product keeps its choice), and the server's 409 for turning it off with stock is shown as the form's alert.
- **URL-driven filters** (`products`, `inquiries`). Links from the dashboard and the bell open the lists already filtered, so the filters live in the address. `ProductsPage` reads `?expiry=expired|soon` (anything else means Any) and `?lowStock=1` from `useSearchParams` on every render, shows them in the **Expiry** select (Any, Expired, Expiring soon) and the **Low stock only** switch, includes both in the list's query key, writes a change back to the address with `replace` and returns to page 1 when a filter changes. `InquiriesPage` does the same for `?followUp=due` and the **Follow-up due** chip (it keeps the status chip as local state; arriving at `?status=New`, the bell's link, selects **New** and clears the search, and choosing any chip removes the parameter). Because the address is the source of truth, following a bell link while the page is already open changes the view instead of being ignored.
- **Why `dashboard` imports `products`.** A dashboard row's **Write off** posts an `Expired` movement for the lot's whole balance through `productsApi.recordStock` (the ordinary stock-movement call, so no new endpoint) and the row links to the product page; `products` exports `productsApi` through its `index.ts` for that, instead of the dashboard keeping a second copy of the stock API. `ExpiryRow` confirms in the shared `Modal`, shows the server's message there when the balance changed meanwhile, and invalidates `['admin']` so the cards, the list, the stock panel and the bell all refresh. The Write off button and the product link are shown only to a user who holds `products`.
- **`formatExpiryDate`** (`shared/lib/format.ts`) formats a `yyyy-MM-dd` expiry date with its year ("Dec 21, 2026"), as UTC so the day never shifts; the batches table and the dashboard list both use it (the existing `formatDateOnly` gives "Mon, Dec 21", without the year, which suits a follow-up date at most a year away but not an expiry date years ahead).
- **The bell's freshness.** Because the notifications query is `['admin', 'notifications']`, every mutation that already invalidates `['admin']` (stock movement, sale and void, batch edit, product save, write off, follow-up and status changes) refreshes it, and so does a System Config save; a change made elsewhere shows up on the 60-second refetch or when the window regains focus.

**The audit log** is its own slice, `audit`, with one page (`AuditLogPage`, exported through `index.ts`) and a read-only `api.ts` (`GET /admin/audit` and `GET /admin/audit/filters`; the slice has no write call). `SLICES` lists it as `audit: []`: it imports no other slice, only `shared` (`DatePicker`, `Field`, `FilterBar`, `Pagination`, `SortableHeader`, `SortSelect`, `useDebouncedSearch`, `formatDateTime`, `todayInManila`), so it adds no edge and cannot form a cycle. It does not even read `useAuth`: the page is guarded by `<ProtectedRoute permission="audit">` in `App.tsx` and the menu link comes from `modulePaths` in `auth/access.ts` (`audit` -> `/admin/audit`, label "Audit log", last in menu order, so it is the last landing choice for a user who holds nothing else). The page keeps its filters (`from`, `to`, `role`, `actorId`, `area`), the debounced search text and the page number in state; any filter change returns to page 1; both queries live under `['admin', 'audit', ...]` and the list keeps the previous page on screen while the next loads (`keepPreviousData`). Times use `formatDateTime` (the viewer's time zone) while the day filters are plain `yyyy-MM-dd` strings the server reads as Philippine days, and the date range is limited to today or earlier by the picker's `max`. The Role and User dropdowns narrow each other client-side from the one filters answer (a role leaves the users who hold it; a chosen user leaves only their roles). The log is a `<table>` with one `<tbody>` per entry (its row, plus a details row under it while open, an accordion); an entry with changes or sign-in details has a **Details** button, an icon-only ellipsis with a "Details" tooltip (its accessible name is "Details for {summary}") that toggles the details row with the Field/Before/After table. On a phone the table is restyled as cards, so the roles are spelled out on the elements. Neither the admin area nor the shop is capped to a centred column any more: `.container` has no maximum width (side padding 1rem, 1.5rem from 900px), so admin content fills the space beside the sidebar and the shop fills the window; the product grid goes from 2 columns on a phone to 3, 4 (960px), 5 (1400px) and 6 (1800px). The area badge text goes through `areaLabel` (the server's `SignIn` reads "Sign in").

Imports use the alias `@/` = `src/` (`tsconfig.app.json` `paths` + `vite.config.ts` `resolve.alias`; Vitest reads the Vite
config). Inside one slice use relative imports (`./api`); everything else uses `@/`.

`shared/test/**` is the one exemption from "shared imports nothing above it": it is test scaffolding that renders the whole
app (`renderApp`) and builds fixtures for every slice. It still has to go through the slices' `index.ts`. Likewise, test files
inside a slice may import `@/app/AppProviders` (integration tests render the composition root); production code may not.

## Shared or feature?

Rule of thumb: **used by two or more slices and domain-agnostic => `shared`**. Otherwise it belongs to the slice that owns the
concept.

- `ProductPicker`: the product search of the order form and the New sale form; each passes its own request and wording -> `shared`.
- `Field`, `Modal`, `Pagination`, `formatMoney`, `splitErrors`, the HTTP client: generic, used by several slices -> `shared`.
- `ProductCard`: only the public catalog shows it -> `catalog`, even though it looks like a "component".
- `Paged<T>` and `ProductType`: shapes used by several slices (the public catalog and staff products both speak
  `ProductType`) -> `shared/api/types.ts`.
- The inquiry cart, permission keys: a domain concept with one owner -> its slice; others use it through `index.ts`.

Do not promote something to `shared` just because it *might* be reused. Start in the slice; move it when a second slice needs
it. If it is domain-specific, prefer exposing it from the owning slice's `index.ts` when the dependency is natural
(`useAuth`, `PermissionKey`).

**Offline.** `AppProviders` sets `networkMode: 'always'` for every mutation, so a change made offline fails at once with its usual error. TanStack Query's default holds it while the browser is offline and sends it later, unseen, when it may have been entered again. Queries keep the default.

**Toasts** (Sonner) report the result of an action: call `notify.success`, `notify.warning` or `notify.error` from `shared/lib/notify.ts`; do not import `sonner` in a feature. `AppToaster` (`shared/components`) is mounted once in `AppProviders`, bottom right, in a region named "Messages"; colours are in `global.css`. Success fades, warning stays 8 seconds with a close button, error stays until closed. Form and page errors stay inline (`alert alert--error`), next to what needs fixing; an error is a toast only where the message would sit away from the click (the status buttons on Inquiries). Tests look the text up with `findByText`; `shared/test/setup.ts` dismisses leftover toasts.

**Filter rows.** The filters above an admin list are one `FilterBar` (`shared/components`): a `role="search"` row that takes `TextFilter`, `SelectFilter`, `ToggleField`, a `chips` group or a `Field` with a `filters__*` width class. Search boxes and dropdowns share one width (13rem to 16rem), a `chips` group takes its own row above them; the row wraps on a narrower screen and gives each field its own line on a phone. Pills filter one list; moving between pages or views uses underlined `tabs` (Purchasing, and Reports, which shows one report at a time named by `?report=`). There is no Search button: a server-side search uses `useDebouncedSearch(onTerm)` (`input` for the box, `term` for the query, `onTerm` to go back to page 1); a fully loaded list (Users, System Config) filters in the browser with `matches`. System Config filters on the saved text and always keeps a row that has a draft, so nothing unsaved is hidden; a draft put back to the saved text is dropped when focus leaves its row, and adding a setting clears the filters so the new row shows.

**Column sorting.** A page keeps a `Sort` (`shared/lib/sorting`: `{ by, dir }`) in state and declares its columns once (`SortColumn[]`: key, label, class). `SortableHeader` renders one `<th>` with `aria-sort`, a real button and an arrow; action columns stay plain `<th>`s. Below 720px the tables become cards with a hidden header row, so the header is plain text there and `SortSelect` with `phoneOnly` takes over; a list of cards (Products, Orders) uses `SortSelect` alone. A server-paged list uses the API's sort names as keys, spreads `...sortParams(sort, initial)` into the request (nothing is sent for the initial order), keeps the sort in the query key and goes back to page 1 on a change. A fully loaded list calls `sortRows(rows, sort, values)`: text ignores case, blanks come last, equal rows keep the server's order, and a column whose order is the server's own sorts by row index. System Config sorts by the saved text, so a row does not move while it is edited.

## Motion

Four small effects, each built once in `shared`: toggles, a gliding highlight, loading shapes, and panels and windows that open from their button.

- **Times.** The durations and the one curve are CSS variables on `:root` in `global.css` (`--motion-toggle`, `--motion-glide`, `--motion-reveal`, `--motion-panel`, `--motion-window`, `--motion-ease`); the animations are in its "motion" section. The 200 ms before loading shapes show is in `useSlow.ts`.
- **What moves.** Only `transform` and `opacity`, plus the text colour of pills and tabs. Nothing waits for an animation, and the resting look never depends on a measured position.
- **Reduced motion** is handled in CSS, by the `prefers-reduced-motion: reduce` block at the end of the "motion" section. Keep it last, and add to it when you add an animation. The dropdown's selector sits in its own `@supports` there, so a browser that does not know it keeps the rest of the rule.

| Piece | What it does | How a screen uses it |
|-------|--------------|----------------------|
| `useGlide(value, startFrom?)` | The highlight of pills, period buttons or underlined tabs slides from the old choice to the new one. On another line, or with no choice before, it fades in. Nothing moves on first show | Give the group the returned ref and the class `glide`. The chosen item is found by `aria-pressed`, `aria-current="page"` or a checked radio. `startFrom` is for tabs that are two pages (`PurchasingTabs`) |
| `Loading` | The status words for screen readers at once; grey shapes (hidden from them) after 200 ms. Shapes: `table`, `cards`, `list`, `products`, `stats`, `form` | `<Loading label="Loading users…" shape="table" />` while the query is pending; `items` changes the number of shapes |
| `useReveal(pending)` (in `useSlow.ts`) | The class `reveal`, a fade for content that takes the place of shapes that were on screen. Sooner than 200 ms there is no fade | Call it where it stays mounted while loading ends, and put the class on the content. `useSlow(active)` is the delay underneath |
| `Modal` with `openFrom.ts` | The backdrop and window fade in. From 720 px wide the window also starts slightly small and at most 24 px towards its button; without a visible button, and on a phone, it only fades | Pass `returnFocusTo`, the button that opened it (also where focus goes on closing) |
| Panels (CSS only) | The date calendar, the notification panel and, where the browser lets us style it, the dropdown list grow from their button | Nothing to do. A calendar aligned right uses `filters__date--end` |
| `ToggleField` (in `Field.tsx`) | A real checkbox drawn as a switch (`role="switch"`) | `<ToggleField id label checked onChange />` |

**Closing is immediate** for panels and windows. A closing animation would keep a window alive after it is done, with a risk of flicker and of a second click landing on it.

**Toggle or checkbox?** "Is this on or off?" is a toggle. Ticking several items from a list is a checkbox (the modules on the Roles page). A toggle in a filter bar works at once; in a form it takes effect on **Save**.

**Loading shapes are for a first load.** Lists that filter, sort or page keep the present rows meanwhile (`keepPreviousData`).

**A refresh of an admin page** first checks the sign-in. `ProtectedRoute` shows its `loading` prop meanwhile: `AdminLoading`, the top bar and the empty sidebar, with grey lines after 200 ms.

## Adding a slice

1. Create `src/features/<name>/` with the page(s), `api.ts` (calls through `@/shared/api/client`), `types.ts`, and tests
   beside the code.
2. Add `index.ts` exporting only what other code needs (the page component, public types, hooks).
3. Register it in `SLICES` in `eslint.config.js` with the slices it may depend on (usually `[]` or `['auth']`).
4. Add the route in `src/app/App.tsx`, importing from `@/features/<name>`; wrap it in `<ProtectedRoute permission="...">` for
   admin modules.
5. Add the navigation entry: admin modules are listed in `modulePaths` in `features/auth/access.ts` (give it a `group` to fold it under a
   sidebar heading, next to the rest of that group) (also add the key to
   `PermissionKey` in `features/auth/types.ts`, plus the backend permission); public links live in
   `app/layouts/PublicLayout.tsx`.
6. Run `npx tsc -b`, `npm run lint`, `npx vitest run`.

## Tests and mocks

- Tests are colocated: `Foo.test.tsx` beside `Foo.tsx`. App-level behaviour (layouts, route table) is tested in `app/`.
- `shared/test/mockApi.ts` replaces `fetch`; routes are keyed `"GET /api/..."`, and an unmocked call fails the test.
- `shared/test/render.tsx`: `renderApp(url)` renders providers + routes at a URL; `renderRoute(element, {path, url})` renders one
  element with route params.
- `shared/test/auth.ts`: `signedIn(role, name?, permissions?)` stores a token and returns the `/api/auth/me` route for `mockApi`.
- `shared/test/fixtures.ts`: builders such as `catalogProduct()`, `adminProduct()`, `rolesMatrix()`.
- `shared/test/setup.ts` (Vitest `setupFiles`): jest-dom matchers, cleanup, mock restore, `localStorage.clear()`.
- Most tests drive the real UI through `renderApp` with a mocked API, so they survive internal refactors as long as routes,
  accessible names and API calls stay the same.

## Lint rules

`npm run lint` enforces the table above with plain `no-restricted-imports` overrides (no extra dependency), error level, per folder
in `frontend/eslint.config.js`:

- `src/shared/**` (except `shared/test`): no `@/features`, `@/app` or relative equivalents.
- `src/features/<x>/**`: no deep `@/features/<y>/...`, no `@/features/<x>` (own alias), no slice not allowed by `SLICES`,
  no `../` relative imports, no `@/app` (tests excepted).
- `src/app/**`, `src/shared/test/**`: no deep `@/features/<y>/...`.

Each rule carries a message that says what to do instead. To see one fail, add `import { x } from '@/features/auth/access'` to
any file under `features/products/` and run `npm run lint`.
