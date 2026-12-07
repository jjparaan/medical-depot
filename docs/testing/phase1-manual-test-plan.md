# Medical Depot — Phase 1 Manual Test Plan

Hand-run acceptance test for phase 1 (public catalogue, inquiry, staff tools, dashboard, users).
Expected results come from the spec (`docs/superpowers/specs/2026-12-04-medical-depot-design.md`) and the current UI text.

---

## 0. Setup

**Start fresh** so the numbers below match. Stop the API first, then:

```powershell
$env:PGPASSWORD = 'postgres'
psql -U postgres -h localhost -c "DROP DATABASE IF EXISTS medical_depot WITH (FORCE)"
```

(No `psql` on PATH? Use `& "C:\Program Files\PostgreSQL\17\bin\psql.exe" ...`.)

Run the app (two terminals):

```powershell
dotnet run --project backend/src/MedicalDepot.Api        # http://localhost:5080
```
```powershell
cd frontend; npm run dev                                 # http://localhost:5173
```

Use **http://localhost:5173** for everything. Test on a **desktop window and a phone-sized view** (browser dev tools → 375 × 812, and once at 320 wide).

### Accounts

| Role | Username | Password | Notes |
|---|---|---|---|
| Owner | `owner` | `Owner#12345` | Seeded (dev only) |
| Staff | `staff` | `Staff#12345` | You create this in scenario S4 |
| Investor | `investor` | `Invest#12345` | You create this in scenario S4 |

### Demo data on a fresh database

12 products, 5 categories (Pain Relief, Vitamins & Supplements, First Aid, Diagnostic Devices, Mobility Aids).

| SKU (internal) | Product | Price ₱ | Cost ₱ | Stock | Reorder | Rx | Published |
|---|---|---|---|---|---|---|---|
| PCM500 | Paracetamol 500mg Tablet | 4.50 | 2.80 | 400 | 50 | – | ✔ |
| IBU200 | Ibuprofen 200mg Tablet | 6.00 | 3.50 | 30 | 50 | – | ✔ (low) |
| AMX500 | Amoxicillin 500mg Capsule | 12.00 | 7.50 | 120 | 40 | **Rx** | ✔ |
| VITC500 | Vitamin C 500mg Tablet | 5.00 | 3.00 | **0** | 100 | – | ✔ (out) |
| MULTI30 | Multivitamin Tablets (30s) | 350.00 | 240.00 | 25 | 10 | – | ✔ |
| ALC500 | Isopropyl Alcohol 70% 500ml | 95.00 | 60.00 | 80 | 20 | – | ✔ |
| BAND100 | Adhesive Bandages (100 pcs) | 120.00 | 75.00 | 12 | 15 | – | ✔ (low) |
| BPM-D01 | Digital Blood Pressure Monitor | 1,850.00 | 1,300.00 | 14 | 5 | – | ✔ |
| THERM-IR | Infrared Forehead Thermometer | 950.00 | 640.00 | 22 | 8 | – | ✔ |
| OXI-F1 | Fingertip Pulse Oximeter | 1,200.00 | 800.00 | 3 | 5 | – | ✔ (low) |
| WC-STD | Standard Wheelchair | 7,800.00 | 5,600.00 | 6 | 2 | – | ✔ |
| CRUTCH-AL | Aluminum Crutches (pair) | 1,450.00 | 980.00 | 9 | 4 | – | **✘ hidden** |

Demo inquiries: **Maria Santos** (New; blood-pressure monitor ×1, thermometer ×1) and **Juan Dela Cruz** (Contacted; Amoxicillin ×2).

**Baseline dashboard (fresh DB):** Products 12 (11 published) · Units on hand 721 · Cost value ₱90,925.00 · Retail value ₱131,460.00 · Low stock 4 · Out of stock 1 · Open inquiries 2.
Low-stock list order: Vitamin C, Ibuprofen, Adhesive Bandages, Pulse Oximeter.

---

## 1. End-to-end flow (the story to walk through, ~25 min)

Do these in order. Each step points to the detailed test cases in section 2.

| # | Who | Do this | Cases |
|---|---|---|---|
| S1 | Consumer (signed out) | Open the shop, search, filter, open a product, add 2 items to the inquiry list (include Amoxicillin for the Rx notice), submit the inquiry | C1–C9 |
| S2 | Owner | Sign in. Dashboard shows the baseline plus your new inquiry (Open inquiries 3) | A1–A3, D1 |
| S3 | Owner | Open Inquiries, find your inquiry, mark it Contacted, then Closed | I1–I3 |
| S4 | Owner | Create the Staff and Investor users | U1–U4 |
| S5 | Staff | Sign in as Staff. Create a product, receive stock, sell stock, try to oversell, hide the product | P1–P9, ST1–ST6 |
| S6 | Investor | Sign in as Investor. See the dashboard (costs included), confirm nothing is editable and other pages are blocked | R1–R4 |
| S7 | Consumer | Confirm the shop reflects staff changes (new product visible, hidden product gone, stock label correct, no leaks) | C10–C12, L1–L3 |
| S8 | Anyone | Security and robustness checks | X1–X6 |
| S9 | Phone view | Re-walk S1 and S5 at 375 px and 320 px, and System Config (S10) at 320 px | M1–M12, G14 |
| S10 | Owner | Open System Config: edit several settings and save, add a setting, lower the inquiry quantity limit and confirm the shop enforces it; confirm Staff and Investor cannot see it | G1–G15 |

---

## 2. Test cases

Mark each **P**ass / **F**ail and note anything odd. "Expect" is what must happen.

### 2.1 Public catalogue (signed out) — S1

| ID | Steps | Expect | Result |
|---|---|---|---|
| C1 | Open `/` | Heading "Medicines & medical equipment". 11 products listed (not Aluminum Crutches). Each card shows name, price (₱, two decimals) and "In stock" / "Out of stock" | |
| C2 | Look at the cards for Vitamin C and Paracetamol | Vitamin C shows **Out of stock**; Paracetamol **In stock**. No stock numbers anywhere | |
| C3 | Search `paracetamol` | Only Paracetamol 500mg Tablet. Clear the search → all 11 return | |
| C4 | Search by generic name `ascorbic` | Vitamin C appears | |
| C5 | Search `zzzz` | "No products found." and no error | |
| C6 | Click a category chip (e.g. Diagnostic Devices) | Only its 3 products (BP monitor, thermometer, oximeter). Chip shows pressed state. Click it again or "all" → returns to 11 | |
| C7 | Use the **Type** dropdown (All types, medicine, equipment) | List narrows correctly | |
| C8 | Open **Amoxicillin** | Detail page with price, "In stock", and the prescription notice ("This medicine requires a valid prescription…") | |
| C9 | On a product page click **Add to inquiry list**, add Amoxicillin ×1 and Digital Blood Pressure Monitor ×1, open `/inquiry` | List shows both with quantities, an estimated total (₱12.00 + ₱1,850.00 = ₱1,862.00), and a prescription reminder for Amoxicillin | |
| C10 | Reload the browser on `/inquiry` | The list is still there (kept in the browser) | |

### 2.2 Inquiry submission — S1

| ID | Steps | Expect | Result |
|---|---|---|---|
| Q1 | On `/inquiry` click **Send inquiry** with empty name and phone | Inline errors on name and phone; focus/error text visible; nothing sent | |
| Q2 | Enter name `Test Buyer`, phone `0917 000 1111`, email `not-an-email`, send | Email error shown (or server field error) | |
| Q3 | Fix email (or leave blank), change a quantity to 3 and remove one line, send | "Inquiry sent" page, "Thank you. Our staff will contact you on 0917 000 1111…", prescription reminder if Amoxicillin is still in | |
| Q4 | After success, open `/inquiry` | List is empty ("Your inquiry list is empty.") | |
| Q5 | Try quantity `0`, `-1`, `1000` | Each is rejected or clamped (no crash, no negative) | |
| Q6 | Submit 11 inquiries quickly (re-add an item each time) | The 11th shows "Too many requests. Please wait a minute and try again." Works again after ~1 minute | |

### 2.3 Staff sign-in and access — S2, S5, S6

| ID | Steps | Expect | Result |
|---|---|---|---|
| A1 | Open `/admin` while signed out | Redirected to the sign-in page | |
| A2 | Sign in with a wrong password | "Invalid username or password." Same message for an unknown username | |
| A2b | Sign in as `OWNER` (and ` Owner `) with the right password | Succeeds: usernames are not case sensitive | |
| A3 | Click **Sign in** in the shop nav, sign in as Owner | Lands on the **Dashboard**; the left sidebar shows Dashboard, Products, Inquiries, Users, System Config, then (after a divider) View shop, your name and role, and a Sign out button | |
| A3b | While signed in as Owner, click **View shop** | The shop nav's last link reads **Back to admin** (not "Sign in"; it never flashes "Sign in" on a reload either). Click it → back on the **Dashboard**. Repeat as Staff (lands on Products) and Investor (lands on Dashboard) | |
| A3c | **Sign out**, then open the shop | The last nav link reads **Sign in** again and goes to the login page | |
| A4 | Fail the Owner password 5 times, then use the right one | Account is locked (still refused) for about 5 minutes. **Wait or skip**, then it works again | |
| A5 | Click **Sign out**, press browser Back | Cannot see admin data; sent to sign-in | |
| A6 | Make 11 rapid wrong sign-ins (use a throw-away username so you don't lock Owner) | "Too many sign-in attempts. Please wait a minute and try again." | |

### 2.4 Dashboard — S2

| ID | Steps | Expect | Result |
|---|---|---|---|
| D1 | As Owner open Dashboard on a fresh DB | Matches the **baseline** above (add the inquiry from S1: Open inquiries 3) | |
| D2 | Check the "Low stock items" list | Vitamin C, Ibuprofen, Adhesive Bandages, Pulse Oximeter, with stock vs reorder level | |
| D3 | Later, after stock changes in S5, re-open Dashboard | Units on hand and the cost/retail values move by exactly the quantities × prices you changed | |

### 2.5 Inquiries inbox — S3

| ID | Steps | Expect | Result |
|---|---|---|---|
| I1 | Open Inquiries, filter **New** | Maria Santos and your new inquiry. Each shows the customer's phone/email (tappable), message, and line items with quantities and Rx marks | |
| I2 | On your inquiry click **Mark contacted** | Status becomes Contacted; it leaves the New filter and appears under Contacted | |
| I3 | Click **Close**, then **Reopen** | Closed → shows under Closed; Reopen puts it back to New. Dashboard "Open inquiries" drops by one while Closed | |
| I4 | Click the phone number / email on a card | Opens a dial / mail action with the correct value | |

### 2.6 Users (Owner only) — S4

| ID | Steps | Expect | Result |
|---|---|---|---|
| U1 | Owner → Users | List shows at least the owner account with its role | |
| U2 | Create user: Full name `Test Staff`, username `staff`, password `Staff#12345`, role **Staff** | Appears in the list; the form clears; password is not shown anywhere | |
| U3 | Create username `investor` / `Invest#12345`, role **Investor** | Appears in the list | |
| U4 | Try the same username again, the same username in different capitalisation (`STAFF`), a username with a space, a weak password (`abc`), and an empty name | Clear field-level errors for each; nothing created | |

### 2.6b System Config (Owner) — S10

Signed in as **Owner**. (Numbered 2.6b so the existing section numbers stay stable.)

| ID | Steps | Expect | Result |
|---|---|---|---|
| G1 | Owner → **System Config** | Heading "System Config" and the note "Changes to built-in settings apply immediately. Added settings are stored for future use." A table "System settings" lists the seven built-ins (admin_products_page_size 20, dashboard_low_stock_list_size 10, inquiry_max_per_minute_per_visitor 10, inquiry_max_quantity_per_line 999, product_max_retail_price 10000000, shop_page_size 12, stock_history_rows 200) with columns Name, Value, Remarks, Modified On (date and time in your locale). Name is plain text; Value and Remarks are always editable. Save and Discard are disabled | |
| G2 | Change Value of two rows (e.g. dashboard_low_stock_list_size `5`, stock_history_rows `50`) and edit one Remarks | Each edited row is tinted and shows a **Modified** badge; other rows do not. Save and Discard become enabled | |
| G3 | Click **Save** | Message "Saved 3 settings." (or the number of rows changed); badges disappear; Modified On changed **only** on the edited rows | |
| G4 | Edit a Value and press **Enter** inside any input | Saves exactly like clicking Save | |
| G5 | Edit two rows, click **Discard** | Inputs go back to the saved text; Save and Discard disabled; no request made | |
| G6 | Enter `0`, `1000`, `abc` and `1.5` in `inquiry_max_quantity_per_line`, saving each time | Error under that input each time ("Enter a whole number from 1 to 999."); your typed text is kept; other edited rows are **not** saved either (all or nothing) | |
| G7 | Clear a Value completely and save; paste 501 characters into Remarks and save | "Value is required." / "Remarks must be 500 characters or fewer." under the right input; nothing sent | |
| G8 | **Add setting**: focus is in the Name field. Press **Escape** | Dialog closes and focus is back on the Add setting button. Reopen it and use **Cancel** the same way | |
| G9 | Add: Name `Shop.Banner Text` (a dot and a space), then `9lives` | Error under Name each time ("Use lowercase letters, digits and underscores, starting with a letter (e.g. shop_page_size)."); the hint "Lowercase letters, digits and underscores, e.g. shop_page_size." stays visible. Change to `Shop_BannerText` (capitals are fine), Value `Welcome`, Remarks blank, press **Enter** → dialog closes, "Setting added.", the row is named `shop_bannertext` (lower-cased) and appears in alphabetical position; any unsaved edits in the table are untouched | |
| G10 | Add again with Name `SHOP_BANNERTEXT` (different case), and with `stock_history_rows` | Error under Name: a setting with this name already exists | |
| G11 | Look for any Delete / Remove control, and try `DELETE /api/admin/settings` (e.g. from dev tools) | None in the UI; the API answers 404 or 405 | |
| G12 | Sign in as **Staff**, then as **Investor**; check the sidebar and open `/admin/system-config` | No System Config link; the page shows "Access denied". `/api/admin/settings` returns 403 | |
| G13 | Behaviour check: as Owner set `inquiry_max_quantity_per_line` to `3`, save. In the shop add a product to the inquiry list with quantity `4` and send | The send is refused with "Quantity must be between 1 and 3 for each product." Quantity 3 is accepted. Set it back to `999` afterwards. (Optional: `shop_page_size` `2` makes the shop show 2 per page and `admin_products_page_size` `2` does the same for Products; `product_max_retail_price` `100` makes a price of `150` fail on save.) | |
| G14 | At 320 px wide (browser dev tools, or a phone) open System Config as Owner, edit a Value, then tap **Add setting** | Rows are stacked cards with a visible label above Value, Remarks and Modified On; no horizontal page scroll; every input and button is at least 44 px tall; the edited card shows the tint and the **Modified** badge; the Add dialog fits the screen, its fields and buttons are all reachable and usable, and the page behind it does not scroll | |
| G15 | Upgrade check (only on a database that ran an earlier build): apply the migrations, then open System Config | The seven built-ins now show their snake_case names (e.g. `shop_page_size`) with the values, remarks and Modified On they had before; no dotted duplicates; any custom rows you added keep their names | |

### 2.7 Products (Staff or Owner) — S5

Sign out, sign in as **Staff** (`staff`).

| ID | Steps | Expect | Result |
|---|---|---|---|
| P1 | Sign in as Staff | Lands on **Products**; the sidebar shows Products and Inquiries only (no Dashboard, no Users), then View shop and Sign out | |
| P2 | Products list: search `oxi`; tick **Low stock only** | Search narrows; low-stock filter shows 4 products with red "Low stock: N" badges | |
| P3 | **New product**, leave everything blank, save | Errors on SKU, name, category, price, cost price (each visible); nothing is saved. Category must say it is required | |
| P4 | Enter price `abc` / negative / blank cost | Error text, no request; blank is **not** treated as 0 | |
| P5 | Create: SKU `tst-001` (lowercase), Name `Test Glucometer`, category Diagnostic Devices, type Medical equipment, price `1500`, cost `900`, reorder `3`, **Published** ticked | Saved; you land on its edit page with "Product created." | |
| P6 | Check its SKU in the list | Shown **upper-case** (`TST-001`) | |
| P7 | Create a second product with the same SKU `TST-001` | Field error on SKU (unique), no crash | |
| P8 | Create a product with the same name `Test Glucometer` and a new SKU `TST-002` | Allowed. (Its public link gets a `-2` suffix — check in L2.) | |
| P9 | Create a **Medical equipment** product and tick **Prescription only** | Rejected: Rx is for medicines only | |
| P10 | Create with a new category via the **New category** field | Category is created and selected; product saves | |
| P11 | Edit Test Glucometer: change the price to `1600`, save | "Saved." shown; list shows ₱1,600.00 | |
| P12 | Enter an image URL starting with `http://` | Rejected (must be `https`) | |

### 2.8 Stock ledger (Staff or Owner) — S5

Open **Test Glucometer** (stock starts at 0). Use the Stock panel.

| ID | Steps | Expect | Result |
|---|---|---|---|
| ST1 | Reason **Received**, qty `10`, note `First delivery`, record | Stock on hand 10; history lists "+10 Received" with your name/date and the note | |
| ST2 | Reason **Sold**, qty `4` | Stock 6; history "−4 Sold" (direction is automatic for Sold/Damaged/Expired, + for Received/Returned) | |
| ST3 | Reason **Sold**, qty `7` (more than 6) | Refused with a clear message; stock stays 6 | |
| ST4 | Reason **Adjustment**, direction Decrease, qty `1` | Stock 5. Then Increase `2` → 7 | |
| ST5 | Qty `0`, `-3`, `1.5`, `99999999999` | Each rejected with a message; nothing recorded | |
| ST6 | Look for any way to edit or delete a past movement | None exists (ledger is append-only) | |
| ST7 | Open the Products list | Test Glucometer shows "7 in stock"; set reorder level to 10, save → badge turns "Low stock: 7" | |

### 2.9 Investor (read-only) — S6

Sign out, sign in as **Investor**.

| ID | Steps | Expect | Result |
|---|---|---|---|
| R1 | Sign in as Investor | Lands on the **Dashboard**; the sidebar shows Dashboard only (no Products, Inquiries, Users), then View shop and Sign out | |
| R2 | Dashboard | Shows cost value **and** retail value (₱…); numbers reflect your S5 changes | |
| R3 | Type `/admin/products`, `/admin/inquiries`, `/admin/users` in the address bar | Each shows "Access denied" (or equivalent) with no data | |
| R4 | Sign out, sign in as Investor again after having visited `/admin/users` as Owner earlier in the same browser | Lands on the dashboard, **not** an Access-denied page | |

### 2.10 Shop reflects the changes — S7

| ID | Steps | Expect | Result |
|---|---|---|---|
| C11 | Signed out, open `/` | Test Glucometer is listed (in stock). Aluminum Crutches still absent | |
| C12 | In admin, untick **Published** on Test Glucometer; reload the shop | It is gone from the list; its old URL shows "not found" | |

### 2.11 Public data leak checks — S7 (must all pass)

Open the browser dev tools → Network tab, then use the shop signed out.

| ID | Steps | Expect | Result |
|---|---|---|---|
| L1 | Open `http://localhost:5173/api/catalog/products` | JSON has name, slug, price, `inStock`. **No** cost price, SKU or stock quantity fields or values anywhere | |
| L2 | Open a product detail JSON, e.g. `/api/catalog/products/paracetamol-500mg-tablet` | Same: no cost, SKU or numbers of stock. The slug is name-based (no `pcm500`). Duplicate-name product's slug ends `-2` | |
| L3 | Search the JSON text for `PCM500`, `2.8`, `400` | Not present (apart from coincidental price digits) | |
| L4 | Open `/api/catalog/products/aluminum-crutches-pair` (the unpublished crutches) | 404 | |
| L5 | Open `/api/admin/products` signed out | 401 Unauthorized | |

### 2.12 Security and robustness — S8

| ID | Steps | Expect | Result |
|---|---|---|---|
| X1 | As Staff, open `/admin/dashboard` and `/admin/users` | Access denied for both | |
| X2 | Open `/admin/products/not-a-real-id` | A tidy "not found" / error state, no blank page | |
| X3 | Open `/nonsense` | "Page not found" page with a way back | |
| X4 | In dev tools, change the stored login token (Application → Local Storage) to garbage, reload `/admin` | Sent back to sign-in, no crash | |
| X5 | Inquiry message with `<script>alert(1)</script>` as name and message; then view it in the inbox | Shown as plain text, no alert pops | |
| X6 | Inquiry with phone `+63 917 abc; DROP` | Accepted or rejected sensibly; the tap-to-call link contains digits and `+` only | |

### 2.13 Mobile (375 px and 320 px) — S9

| ID | Steps | Expect | Result |
|---|---|---|---|
| M1 | Shop, product page, inquiry page, login | No horizontal scrolling; text readable | |
| M2 | Tap targets: shop nav links, the admin Menu button and drawer links, brand, category chips, checkboxes, table/card links | Comfortable to tap (≥ 44 px tall); nothing overlaps | |
| M3 | Dashboard stat tiles with large values (after S5 the cost value is ₱90,925.00+) | Number stays inside its tile — no overflow at 320 px | |
| M4 | Product form and stock panel | Fields stack, labels visible, error text visible | |
| M5 | Keyboard only (Tab / Enter / Space) through login and the inquiry form | Every control reachable, visible focus, errors announced next to the field | |
| M6 | Admin at 375 px and 320 px, as Owner: look at the top bar | Slim bar with "Medical Depot Admin" and a **Menu** button (no sidebar, no horizontal scroll). The Menu button is announced as collapsed | |
| M7 | Tap **Menu** | A drawer slides in from the left (not wider than about 85% of the screen) over a dimmed backdrop, with Dashboard, Products, Inquiries, Users, System Config, View shop, your name and role, Sign out and a **Close menu** button. Focus is on the first link; the page behind does not scroll; Tab and Shift+Tab stay inside the drawer | |
| M8 | With the drawer open press **Escape** (keyboard), tap the dimmed backdrop, tap **Close menu**, tap **Menu** again | Each closes the drawer, focus returns to the Menu button and the page scrolls again | |
| M9 | Open the drawer and tap a link (also try the link of the page you are already on) | The drawer closes and you land on that page; the current page link is highlighted | |
| M10 | Closed drawer, keyboard only: Tab from the Menu button | Focus goes straight to the page content; no hidden drawer link takes focus | |
| M11 | Staff (2 links) and Investor (1 link) at 320 px | Same Menu button and drawer layout as Owner, just fewer links | |
| M12 | Desktop (900 px or wider), every role in turn (Owner, Staff, Investor) | A fixed ~232 px sidebar is on the **left** for every role (never a top nav, no Menu button): role-filtered links, a divider, View shop, your name and role and Sign out at the bottom. The current page link is highlighted; hover and keyboard focus are visible; links are at least 44 px tall; the content to its right keeps a max width of about 1100 px. Narrow the window below 900 px and the sidebar becomes the Menu drawer | |

---

## 3. Known limits (don't log as bugs)

- Owner **cannot disable a user or change a password** in this phase.
- Custom (added) settings are only stored: nothing reads them yet. Settings cannot be deleted. The cache is per API process, so with several instances a change reaches the others only after a restart.
- No payments, online ordering, images upload, batches/expiry, reports export, or audit log (later phases).
- Inquiry status can move freely (New ⇄ Contacted ⇄ Closed) by design.
- If the API runs behind a proxy without `ForwardedHeaders__Enabled=true`, every visitor shares one rate-limit bucket (not relevant on localhost).
- A locked account stays locked ~5 minutes; the login limiter slows but cannot stop a distributed lock-out.

## 4. Sign-off

| Area | Passed | Failed | Notes |
|---|---|---|---|
| Public shop (C, Q, L) | | | |
| Staff tools (P, ST, I) | | | |
| Auth, roles, users (A, U, R, X) | | | |
| System Config (G) | | | |
| Dashboard (D) | | | |
| Mobile (M) | | | |

Tester: ________________  Date: ____________  Build: `git rev-parse --short HEAD`
