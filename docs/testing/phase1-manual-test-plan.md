# Medical Depot — Phase 1 Manual Test Plan

Hand-run acceptance test for phase 1 (public catalogue, inquiry, staff tools, dashboard, users, system config, roles & access), for sales, inquiry follow-up and the audit log.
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
| SuperAdmin | `superadmin` | `Superadmin#12345` | Seeded (dev only); the only account that sees System Config and Roles by default |
| Owner | `owner` | `Owner#12345` | Seeded (dev only) |
| Staff | `staff` | `Staff#12345` | You create this in scenario S4 |
| Investor | `investor` | `Invest#12345` | You create this in scenario S4 |

### Demo data on a fresh database

Demo seeding is **off** in `appsettings.Development.json`. To get the data below, start the API once against an empty
database with `Seed__DemoData=true` (the seeder does nothing if any product exists).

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
| S9 | Phone view | Re-walk S1 and S5 at 375 px and 320 px, and System Config (S10) and Roles (S11) at 320 px | M1–M12, G14, RB14 |
| S10 | SuperAdmin | Open System Config: edit several settings and save, add a setting, lower the inquiry quantity limit and confirm the shop enforces it; confirm the Owner, Staff and Investor cannot see it | G1–G15 |
| S11 | SuperAdmin, then each role | Open Roles, change what Staff and Investor can open, confirm the change applies without signing in again, confirm SuperAdmin is locked, the System Config and Roles cells are SuperAdmin only, the Users cell is Owner and SuperAdmin only, and an emptied role gets the no-access page | RB1–RB19, CR1–CR8 |
| S12 | Owner, then Staff, Investor and SuperAdmin | Record a sale from an inquiry (editing a price), see stock fall and the dashboard figures move, try a shortage, void a sale, confirm Reopen is refused while an inquiry is sold and allowed after the void, then check what each role may do | SL1–SL19 |
| S13 | Staff, then Owner and Investor | Add notes to an inquiry, set, change and clear a follow-up date, see the Overdue and Due today badges and the **Follow-up due** chip with its count, close an inquiry and record a sale and confirm the date clears, then check the Dashboard card and its View link and what an Investor sees | FU1–FU12 |
| S14 | Owner and SuperAdmin, then Staff and a custom role | Make a handful of changes (record and void a sale, edit a product price, add stock, create and reset a user, change a role's access and a setting, change an inquiry's status, follow-up and notes, sign in correctly, wrongly and into a lockout), read each one back on the **Audit log** with its before and after values, filter and search the log, check that no password appears anywhere, grant the Audit log to Staff and to a custom role, and look at it on a phone | AU1–AU12 |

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
| A3 | Click **Sign in** in the shop nav, sign in as Owner | Lands on the **Dashboard**; the left sidebar shows Dashboard, Products, Inquiries, Reports, Users, Audit log (no System Config, no Roles), then (after a divider) View shop, your name and role, and a Sign out button | |
| A3b | While signed in as Owner, click **View shop** | The shop nav's last link reads **Back to admin** (not "Sign in"; it never flashes "Sign in" on a reload either). Click it → back on the **Dashboard**. Repeat as Staff (lands on Products) and Investor (lands on Dashboard) | |
| A3c | **Sign out**, then open the shop | The last nav link reads **Sign in** again and goes to the login page | |
| A3d | Sign in as `SUPERADMIN` (username case does not matter) | Lands on the **Dashboard**; the sidebar shows Dashboard, Products, Inquiries, Reports, Users, System Config, Roles, Audit log, then View shop, your name and role (SuperAdmin) and Sign out | |
| A4 | Fail the `staff` password 3 times in a row, then use the right one | The first two failures say "Invalid username or password". The third (and every later attempt, even with the right password) shows "Your account is locked after 3 failed sign-in attempts. Please contact an administrator to unlock it." and signs nobody in. It stays locked until a SuperAdmin unlocks it (see U12). Fail twice, sign in correctly, then fail twice again: not locked, because a correct sign-in resets the count | |
| A5 | Click **Sign out**, press browser Back | Cannot see admin data; sent to sign-in | |
| A6 | Make 11 rapid wrong sign-ins (use a throw-away username so you don't lock Owner) | "Too many sign-in attempts. Please wait a minute and try again." | |

### 2.4 Dashboard — S2

| ID | Steps | Expect | Result |
|---|---|---|---|
| D1 | As Owner open Dashboard on a fresh DB | Matches the **baseline** above (add the inquiry from S1: Open inquiries 3) and **Follow-ups due 0** next to Open inquiries | |
| D2 | Check the "Low stock items" list | Vitamin C, Ibuprofen, Adhesive Bandages, Pulse Oximeter, with stock vs reorder level | |
| D3 | Later, after stock changes in S5, re-open Dashboard | Units on hand and the cost/retail values move by exactly the quantities × prices you changed | |

### 2.4b Reports (Owner, Investor, SuperAdmin)

Reports show **demand (inquiries), not revenue**. Dates are Philippine time. (Numbered 2.4b so the existing section numbers stay stable; case ids are RP1 to RP10 because R1 to R4 are already used by section 2.9.)

| ID | Steps | Expect | Result |
|---|---|---|---|
| RP1 | As Owner click **Reports** in the sidebar | Four reports are shown (Most inquired products, Demand vs stock, Inquiry volume, Open inquiries by age) and the **30 days** button is selected (pressed) | |
| RP2 | Sign in as Investor, then as Staff; open `/admin/reports` as Staff | Investor sees a **Reports** link (and no Users or Products link) and the page loads. Staff has no Reports link and `/admin/reports` shows "Access denied" | |
| RP3 | On the public shop submit three inquiries for two products (two for product A, one for product B), then as Owner open Reports (30 days) | In Most inquired products the product with more inquiries (A) ranks first; its inquiries and units match what you sent; with no earlier inquiries the change text reads **New** | |
| RP4 | In Products > Stock take one product's stock to 0 and another's below its reorder level, make sure both have been inquired about, then reload Reports | Both appear under Demand vs stock with the right badge (out of stock or low), and the out-of-stock product is listed first | |
| RP5 | Press 7 days, 30 days, 90 days and All time in turn | The first three reports reload for each period; Open inquiries by age does not change or reload; the pressed button follows your choice | |
| RP6 | In Inquiry volume read the sentence at the top and the three key numbers (busiest day, busiest weekday, average), then compare the columns with your test inquiries (hover a column, tap it on a phone, or focus the chart and use the arrow keys); submit an inquiry at about 11:30 pm Philippine time (or note the time of one sent then) | The sentence gives the total for the period and says up, down or the same as the period before (nothing is compared for **All time**); when every inquiry is recent it says "All of them came in the last N days"; the busiest column is darker and labelled, a day with none is a thin tick, the line under the chart names the column you are on ("14 Dec: 1 inquiry", also for a day with none) and goes back to the busiest when you move away or press Escape, the weekday chart does the same, and every column has a readable label ("9 Dec: 5 inquiries"), and the late-evening inquiry is counted on that Philippine day, not the next one | |
| RP7 | In Open inquiries by age note the counts, change one New inquiry to Closed in the inbox, then refresh Reports | That inquiry is no longer counted in the age buckets or listed among the oldest | |
| RP8 | Press **Export CSV** on each of the four reports; create a product named `=1+1`, inquire about it and export the Most inquired products report | Each file downloads and opens in Excel with correct characters (no garbled accents or peso signs); the `=1+1` product appears as the text `'=1+1`, not as a formula result | |
| RP9 | As SuperAdmin set `report_range_days` in System Config to `14, 60,180,60` and save; reload Reports as Owner; then try `abc`, `0` and seven numbers; finally put it back to `7,30,90` | It saves as `14,60,180`; Reports offers 14, 60, 180 and All time with **14** selected. Each bad value shows "Enter 1 to 6 whole numbers of days from 1 to 3,650, separated by commas." and nothing is saved | |
| RP10 | Open Reports at 375 px wide | The report tables become cards, the page does not scroll sideways, and the range buttons wrap onto more than one line if needed | |

### 2.5 Inquiries inbox — S3

| ID | Steps | Expect | Result |
|---|---|---|---|
| I1 | Open Inquiries, filter **New** | Maria Santos and your new inquiry. Each shows the customer's phone/email (tappable), message, and line items with quantities and Rx marks | |
| I2 | On your inquiry click **Mark contacted** | Status becomes Contacted; it leaves the New filter and appears under Contacted | |
| I3 | Click **Close**, then **Reopen** | Closed → shows under Closed; Reopen puts it back to New. Dashboard "Open inquiries" drops by one while Closed | |
| I4 | Click the phone number / email on a card | Opens a dial / mail action with the correct value | |
| I5 | Submit two or three inquiries from the shop with the same phone number (typed as `0917 123 4567`, `0917-123-4567` and `+63 917 123 4567`) | The inbox (grouped, default) shows **one** customer row with the count (e.g. "3 inquiries", "3 new"); a customer with several inquiries is collapsed, a customer with one inquiry is already expanded | |
| I6 | Submit another inquiry using a different phone number but the same email as an existing customer | It joins that customer (same email links them); a different phone and a different email stays a separate customer | |
| I7 | On a grouped customer with 2+ new inquiries click **Mark all new as contacted** | All of that customer's new inquiries become Contacted in one action; the header counts update | |
| I8 | Select the **Contacted** filter for a customer who also has new or closed inquiries | The customer still shows the whole-history counts, but only the Contacted inquiries are listed under them | |
| I9 | Untick **Group by customer** | A flat list of compact rows, each with the customer name and contact links. Type part of a name, phone or email in the search box: both views filter (the search waits a moment after typing) | |
| I10 | Open Inquiries at 375 px width | The customer header wraps (name, contacts, counts, Show/Hide, bulk button), nothing overflows horizontally | |

### 2.6 Users (Owner only) — S4

| ID | Steps | Expect | Result |
|---|---|---|---|
| U1 | Owner → Users | List shows at least the owner account with its role | |
| U2 | Click **Add user** (the page shows a table and no form until you do). Full name `Test Staff`, username `staff`, password `Staff#12345`, role **Staff**, Add user | The dialog closes, "User added." shows and the account appears in the table; reopening the dialog shows an empty form; password is not shown anywhere | |
| U3 | Add username `investor` / `Invest#12345`, role **Investor** | Appears in the table | |
| U4 | In the Add user dialog try the same username again, the same username in different capitalisation (`STAFF`), a username with a space, a weak password (`abc`), and an empty name | Clear field-level errors for each, the dialog stays open; nothing created. Cancel or Esc closes it and focus returns to the Add user button | |
| U5 | In Users click **Edit** on `staff`, change Full name, Save | Name changes in the list; the dialog closes | |
| U6 | Sign in as `staff` in a second browser/profile, then as Owner change that user's role to Investor | The second browser's next action returns to Sign in; signing in again shows the Investor view (Dashboard and Reports only) | |
| U7 | Untick **Active** on `staff`, Save | The row shows an **Inactive** badge (muted); the staff browser is signed out at once; signing in as `staff` shows the usual "Invalid username or password" | |
| U8 | Tick **Active** again, Save | `staff` can sign in again | |
| U9 | In the Edit dialog use **Reset password** with `Staff#54321`; then try the old and the new password | The old password and the old session stop working; the new one signs in. A too-short password shows an error on the field and changes nothing | |
| U10 | Look at the Owner's own row, and as SuperAdmin at the Owner and SuperAdmin rows | The Owner has no Edit button on their own row; a SuperAdmin can edit the Owner account (role fixed, read-only) but has no Edit on their own row; the Owner never sees a SuperAdmin row | |
| U11 | Look at the Users page at phone width (375px) and open an Edit dialog | The table becomes one card per account, each value with a label above it, and nothing scrolls sideways. In the dialog the **Active** checkbox sits level with its label and is the same green square as every other checkbox in the app (Roles page, Inquiries "Group by customer") | |
| U12 | Fail the `staff` password 3 times, then as Owner open Users and Edit `staff`; then repeat as SuperAdmin | The row shows a red **Locked** badge. The Owner's dialog says "Account locked… Only a SuperAdmin can unlock it" and has no Unlock button; also resetting the password there does **not** unlock. The SuperAdmin's dialog has **Unlock account**: after clicking it the notice becomes "Account unlocked. They can sign in again.", the badge disappears from the table, and `staff` can sign in with the right password | |

### 2.6b System Config (SuperAdmin) — S10

Signed in as **SuperAdmin**. (Numbered 2.6b so the existing section numbers stay stable.)

| ID | Steps | Expect | Result |
|---|---|---|---|
| G1 | SuperAdmin → **System Config** | Heading "System Config" and the note "Changes to built-in settings apply immediately. Added settings are stored for future use." A table "System settings" lists the eight built-ins (admin_products_page_size 20, dashboard_low_stock_list_size 10, inquiry_max_per_minute_per_visitor 10, inquiry_max_quantity_per_line 999, product_max_retail_price 10000000, report_range_days 7,30,90, shop_page_size 12, stock_history_rows 200) with columns Name, Value, Remarks, Modified On (date and time in your locale). Name is plain text; Value and Remarks are always editable. Save and Discard are disabled | |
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
| G12 | Sign in as **Owner**, then as **Staff**, then as **Investor**; check the sidebar and open `/admin/system-config` | No System Config link; the page shows "Access denied". `/api/admin/settings` returns 403 | |
| G13 | Behaviour check: as SuperAdmin set `inquiry_max_quantity_per_line` to `3`, save. In the shop add a product to the inquiry list with quantity `4` and send | The send is refused with "Quantity must be between 1 and 3 for each product." Quantity 3 is accepted. Set it back to `999` afterwards. (Optional: `shop_page_size` `2` makes the shop show 2 per page and `admin_products_page_size` `2` does the same for Products; `product_max_retail_price` `100` makes a price of `150` fail on save.) | |
| G14 | At 320 px wide (browser dev tools, or a phone) open System Config as SuperAdmin, edit a Value, then tap **Add setting** | Rows are stacked cards with a visible label above Value, Remarks and Modified On; no horizontal page scroll; every input and button is at least 44 px tall; the edited card shows the tint and the **Modified** badge; the Add dialog fits the screen, its fields and buttons are all reachable and usable, and the page behind it does not scroll | |
| G15 | Upgrade check (only on a database that ran an earlier build): apply the migrations, then open System Config | The seven built-ins now show their snake_case names (e.g. `shop_page_size`) with the values, remarks and Modified On they had before; no dotted duplicates; any custom rows you added keep their names | |

### 2.6c Roles and access (RBAC) — S11

Signed in as **SuperAdmin** unless a case says otherwise. Cases that need two roles at once are easiest with a second browser profile (or a private window) signed in as the other role. Put every grant back to the defaults when you finish (Owner: Dashboard, Products, Inquiries, Sales, Reports, Users, Audit log; Staff: Products, Inquiries; Investor: Dashboard, Reports).

| ID | Steps | Expect | Result |
|---|---|---|---|
| RB1 | SuperAdmin → **Roles** (on a window wider than 720 px) | Heading "Roles" and the note "Choose which modules each role can open. Changes apply immediately. SuperAdmin always has full access and cannot be changed." Two cards side by side. The left card is a list of roles: SuperAdmin, Owner, Staff, Investor, each with its name and a muted line such as "3 users · 2 of 9 modules" ("1 user" in the singular). SuperAdmin is selected (accent bar on its left and a tinted background). The right card shows SuperAdmin: heading, the muted line "1 user", and a checklist with one row per module (Dashboard, Products, Inquiries, Sales, Reports, Users, System Config, Roles, Audit log), each with a checkbox, its label and a one-line description. Click Owner, Staff and Investor in turn: the right card changes and the ticks match the defaults (Owner has Dashboard, Products, Inquiries, Sales, Reports, Users and Audit log, Staff has Products and Inquiries, Investor has Dashboard and Reports; the list lines read "7 of 9", "2 of 9", "2 of 9"; the Audit log row has no pill on any role). For those three roles the System Config and Roles rows carry a **SuperAdmin only** pill and their boxes are unticked and **disabled** (hover shows "SuperAdmin only"); clicking or pressing Space on them changes nothing. Save and Discard are disabled | |
| RB2 | Select SuperAdmin and try to click its boxes | Every box is ticked and disabled. Clicking changes nothing and Save stays disabled. Tab to the checklist area: it takes keyboard focus (it has no enabled box) so it can be scrolled with the arrow keys | |
| RB3 | Sign in as **Owner**: check the sidebar, open `/admin/system-config` and `/admin/roles`; in dev tools call `GET /api/admin/settings` and `GET /api/admin/roles` | Sidebar shows Dashboard, Products, Inquiries, Reports, Users, Audit log only. Both pages show "Access denied". Both API calls return 403 | |
| RB4 | Select Staff and tick **Users**; select Investor and tick **Inquiries** | Each changed row is tinted, barred and shows the text **Changed**; in the list the Staff and Investor items show a small dot (and the detail note says "unsaved changes"); Owner does not. The list line counts the draft (Staff "3 of 9"). Switching between roles loses nothing: go back to Staff and Users is still ticked. Save and Discard are enabled; **Add role** and **Delete** are disabled. Untick both again: the marks disappear and Save is disabled | |
| RB5 | Make the two edits of RB4 and click **Save** (watch the network tab) | "Saved 2 roles."; exactly one `PUT /api/admin/roles` whose body lists only Staff and Investor; marks gone; after a reload the ticks persist | |
| RB6 | Tick one box, press **Enter** while a checkbox has focus; then make two edits and click **Discard** | Enter saves exactly like Save ("Saved 1 role."). Discard puts the ticks back, nothing is sent | |
| RB7 | **Grant takes effect without signing in again.** Have Staff signed in and on Products. As SuperAdmin tick **Reports** for Staff and save. As Staff reload the page (do not sign in again) | The Staff sidebar now has a Reports link and `/admin/reports` opens; a `GET /api/admin/reports/options` that failed with 403 before now returns 200. (With several API instances a change made on another instance is picked up within `Rbac__RefreshSeconds`, default 30 s.) | |
| RB8 | **Revoke takes effect without signing in again.** As SuperAdmin untick **Products** for Staff and save. As Staff, without signing in again, reload (and, from dev tools, call `GET /api/admin/products` before reloading) | The API call already returns 403; after the reload the Products link is gone and `/admin/products` shows "Access denied" | |
| RB9 | **No-access page.** Untick every Investor box, save, then as Investor reload `/admin` | A page "No access yet": "Your role has no access to any module yet. Ask your administrator." It is inside the admin layout (top bar, sidebar with View shop, your name and **Sign out**, which works). No module link appears. Tick Dashboard for Investor again and reload: you land on the Dashboard | |
| RB10 | **SuperAdmin-only modules cannot be granted.** In dev tools as SuperAdmin send `PUT /api/admin/roles` with `{"roles":[{"name":"Owner","permissions":["dashboard","roles"]}]}`, then the same with `system_config` and with both. Then check `GET /api/admin/roles` | Each call returns 400 with the error on `roles[0].permissions` ("Only SuperAdmin can hold the 'roles' and 'system_config' modules."); nothing is saved (Owner still has the seven defaults). The GET lists the two modules with `superAdminOnly: true` and no non-SuperAdmin role holds them | |
| RB11 | Stop the API (or go offline), edit a tick and Save; then restart/reconnect and Save again | While the API is down a red alert "Could not save the roles. Please try again." appears, the ticks stay as edited and Save stays enabled. After reconnecting, Save succeeds | |
| RB12 | **SuperAdmin cannot be locked out.** Empty Owner, Staff and Investor completely and save; reload as SuperAdmin; restart the API and look at Roles again | SuperAdmin still opens every module. After the restart the three roles are still empty (the seeder never re-adds grants). Restore the defaults. In dev tools `PUT /api/admin/roles` with `{"roles":[{"name":"SuperAdmin","permissions":[]}]}` returns 400 with an error on `roles[0].name` | |
| RB13 | Users page and counts | As Owner the Users list shows the owner account and any Staff/Investor accounts but **not** the superadmin account; signed in as SuperAdmin (needs the Users module, which it always has) the list shows every account including the superadmin. The role choice when creating offers only **Staff** and **Investor** (plus any custom roles you have added; see 2.6d). On Roles the user counts are SuperAdmin 1, Owner 1 and the number of Staff and Investor accounts you created; create another Staff user and the Staff count goes up by one after a reload | |
| RB14 | At 320 px and 375 px wide open Roles as SuperAdmin; then widen beyond 720 px | At 720 px or less the two cards stack: the role list on top (capped at about 14 rem and scrolling inside itself if it is longer) and the detail card below it, both reachable. No horizontal page scroll; every role button, checkbox and its label is at least 44 px tall; the SuperAdmin detail shows disabled, ticked boxes; on other roles the System Config and Roles rows are disabled, unticked and show the **SuperAdmin only** pill. Edit a role: its list item shows the dot and the changed row says **Changed**; Save and Discard are reachable and work the same. Widening returns the side-by-side layout with the selection and the edits kept | |
| RB15 | Keyboard only on Roles (Tab, Space, Enter) | Every role button, enabled checkbox and the Delete, Add role, Discard and Save buttons are reachable with a visible focus; Enter on a role button selects it; Space ticks a checkbox; a save error is listed under the toolbar as "Role: message", shown in the detail card as "Could not save Role: message", and read out as part of the description of that role's checkboxes. If the failed role was not the selected one, it becomes selected so its error is on screen | |
| RB16 | Upgrade check (only on a database from an earlier build): apply the migration and start the API with `Seed__SuperAdminUsername` and `Seed__SuperAdminPassword` set | `SELECT * FROM "RolePermissions" ORDER BY 1, 2` shows eleven rows (Investor dashboard, reports; Owner audit, dashboard, inquiries, products, reports, sales, users; Staff inquiries, products; the reports grants come from the later `AddReportsPermission` migration, the Owner sales grant from `AddSales` and the Owner audit grant from `AddAuditLog`). The Owner no longer has System Config; Staff and Investor behave as before; the superadmin signs in and sees everything | |
| RB17 | **Concurrent edit.** Open Roles in two windows as SuperAdmin. In window A tick Inquiries for Investor and save. In window B (still on the old data) tick Dashboard for Staff and save | Window B shows a red alert "Someone else changed roles. Review and save again."; the list reloads with window A's change (Investor has Inquiries) while B's own unsaved tick stays marked **Changed**. Clicking Save again succeeds. Restore the defaults | |
| RB18 | **Seeder safety (dev).** With `Seed__SuperAdminUsername` set to the name of an existing Staff account, restart the API and read its log | An ERROR line says the account is not a SuperAdmin and was not promoted; the Staff account is still Staff | |
| RB19 | **Scrolling.** Add roles until the list is longer than the card (about a dozen), or make the window short (about 500 px high) | Both cards have a maximum height (about 70% of the window, at most 36 rem): the role list scrolls inside its card and the detail card keeps its header (name, user count and Delete) fixed while only the module checklist scrolls; the page itself does not grow taller as roles are added. With the list or the checklist focused (Tab), the arrow keys and Page Down scroll it; after **Add role** a new role at the bottom of a long list is scrolled into view. At 375 px the same holds with the list capped above the detail | |

### 2.6d Custom roles (SuperAdmin, then Owner) — S11

Signed in as **SuperAdmin** unless a case says otherwise. Run these in order: each case builds on the one before. Put everything back to the defaults when you finish (CR8 removes the last custom roles; Staff: Products and Inquiries).

| ID | Steps | Expect | Result |
|---|---|---|---|
| CR1 | On Roles click **Add role**, enter `Cashier` and confirm. Then tick any box without saving and look at **Add role** | **Cashier** appears at the end of the role list with "0 users · 0 of 9 modules" and is **selected**: the detail card shows Cashier ("0 users") with nothing ticked and **Delete** in its header. While ticks are unsaved on any role **Add role** is disabled | |
| CR2 | Tick **Products** and **Inquiries** for Cashier and **Save**. As Owner open Users, **Add user** and open the role dropdown; create `cashier1` with role Cashier. Sign in as `cashier1` | The Users dropdown offers Staff, Investor and Cashier. `cashier1` is created. Signed in as `cashier1` the menu shows only Products and Inquiries | |
| CR3 | In the add-role dialog try each name in turn: blank, `A` (1 character), `Cash_ier`, `owner`, and `cashier` in lower case | Each is refused with its message under the field (length, characters, or "A role with this name already exists."); no role is created | |
| CR4 | Click **Delete** on Cashier while `cashier1` still has it | The dialog shows "1 account still has this role. Move it first." and the **Delete role** button is disabled | |
| CR5 | As Owner or SuperAdmin move `cashier1` to Staff (Users, Edit). Then **Delete** Cashier | Cashier disappears from the Roles page and from the Users role dropdown | |
| CR6 | Click SuperAdmin, Owner, Staff and Investor in the list in turn | None of them has a **Delete** button in the detail header | |
| CR7 | **Escalation limit.** Create custom roles `Boss` (Products, Reports) and `Helper` (Products). As SuperAdmin untick **Reports** for Owner and Save. As the Owner open Users and **Add user**. Then give Owner back Reports | The role dropdown offers Staff, Investor and Helper but not Boss; a direct create or change onto Boss is refused ("That role is not available to you."). With Reports back, Boss is offered again. | |
| CR8 | **Users is Owner and SuperAdmin only.** As SuperAdmin open Roles and select Staff, Investor, then a custom role. Then select Owner | For Staff, Investor and the custom role the Users row shows an "Owner and SuperAdmin only" pill and its box is disabled and unticked; clicking it does nothing. For Owner the Users row has no pill and its box is ticked and can be changed. A direct `PUT /api/admin/roles` ticking `users` for any role but Owner answers 400 "Only Owner and SuperAdmin can hold the 'users' module." | |
| CR8 | **Clean up.** As Owner or SuperAdmin move the Boss and Helper accounts to Staff (a deactivated account still holds its role, so deactivating it does not free the role), and `cashier1` too if it is still on a custom role. Then **Delete** the Boss and Helper roles | Both roles disappear from Roles and from the Users role dropdown; no custom role is left, and Staff holds Products and Inquiries again | |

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

### 2.8b Sales (Owner, Staff, Investor) — S12

A sale records that an inquiry was paid for **outside the app**. It lowers stock, closes the inquiry, and feeds Revenue and Profit on the Dashboard. Mark as sold needs the **Inquiries** module; **Void sale** needs the **Sales** module and, because the button is on the Inquiries page, the Inquiries module too; the dashboard cards need the **Sales** and **Dashboard** modules (Sales default: Owner and SuperAdmin). Money is in ₱. (Numbered 2.8b so the existing section numbers stay stable; case ids are SL1 to SL19 because S1 to S12 already name the scenarios in section 1.)

**Setup.** Start from the fresh database with the demo data (run section 2.8 afterwards if you want, but note the dashboard values before SL1). Sign in as **Owner**. In the shop (signed out) send five inquiries, one product list each, so you have rows to sell:

| Inquiry | Customer name | Products |
|---|---|---|
| A | `Sale Buyer A` | Paracetamol 500mg Tablet ×10, Digital Blood Pressure Monitor ×1 |
| B | `Sale Buyer B` | Fingertip Pulse Oximeter ×5 (only 3 in stock on a fresh database) |
| C | `Sale Buyer C` | Ibuprofen 200mg Tablet ×2, Isopropyl Alcohol 70% 500ml ×1 |
| D | `Sale Buyer D` | Paracetamol 500mg Tablet ×1 |
| E | `Sale Buyer E` | Adhesive Bandages (100 pcs) ×1 |

The Inquiries rows below are found by customer name (untick **Group by customer** for a flat list if you prefer). The dev-tools cases (SL5, SL11) read ids from the network tab; the API calls need the same `Authorization` header the app sends ("Copy as fetch" on a request in the network tab and edit it).

| ID | Steps | Expect | Result |
|---|---|---|---|
| SL1 | As Owner open the Dashboard and the Products list; note the stock-on-hand figures and the Paracetamol and Blood Pressure Monitor stock (400 and 14 on a fresh database) | Below the stock tiles there is a **Sales** heading with a period selector (**Today**, **7 days**, **This month**, **All time**) where **This month** is pressed, and three cards: **Revenue ₱0.00**, **Profit ₱0.00** (no margin hint while revenue is 0) and **Sales 0** | |
| SL2 | Inquiries: look at the actions on Buyer A (New), then click **Mark as sold** | The New row offers Mark contacted, Close and **Mark as sold**. A dialog "Mark as sold: Sale Buyer A" opens with one group per product: Quantity (`10`, `1`) and Unit price (`4.50`, `1850.00`, the current prices) filled in, a line total under each (₱45.00, ₱1,850.00) and **Total ₱1,895.00**. **Record sale** is enabled. In the network tab the `sale-draft` response has the product, quantity, current unit price and stock on hand, and **no cost price** anywhere. **Cancel** or **Esc** closes the dialog without recording anything and focus returns to the Mark as sold button | |
| SL3 | In the dialog change Paracetamol quantity to `8` and the Blood Pressure Monitor unit price to `1800`; the line totals become ₱36.00 and ₱1,800.00 and the total ₱1,836.00. Click **Record sale** | The dialog closes. The row now has the **Closed** and **Sold** badges and shows the sale: "8 × Paracetamol 500mg Tablet ₱4.50 each ₱36.00", "1 × Digital Blood Pressure Monitor ₱1,800.00 each ₱1,800.00", **Total ₱1,836.00** and "Sold by" your name with the date and time. The Close, Reopen and Mark as sold buttons are gone. In Products > Stock: Paracetamol **392** and the monitor **13**, each with a "−N Sold" entry by your name whose note is "Sale of inquiry" plus 8 characters (the same 8 on both). Both products still list their normal price (₱4.50, ₱1,850.00): the edited price belongs to this sale only | |
| SL4 | Open the Dashboard (**This month**) and compare with SL1 | **Revenue ₱1,836.00**, **Profit ₱513.60** with the hint "28% margin" and **Sales 1** (revenue 1,836.00, cost 8 × 2.80 + 1,300.00 = 1,322.40). Open inquiries is one lower. **Units on hand** is 9 lower, **Inventory value (cost)** is ₱1,322.40 lower and **(retail)** ₱1,886.00 lower (stock on hand is valued at the product's own cost and retail price, not the price you sold at): a sold item leaves the inventory and appears as revenue, so nothing is counted twice | |
| SL5 | With the Owner dashboard open, press **Today**, **7 days**, **This month** and **All time**. Then (dev tools, as Owner) call `GET /api/admin/sales/summary`, `...?period=7d`, `...?period=all` and `...?period=weekly` | The pressed button follows your choice and the cards update (all four periods show the SL3 sale, which was made just now). The calls answer `{ period, from, revenue, cost, profit, margin, salesCount }`: no `period` is the same as `month`; `from` is the start of the period as a UTC instant (for `today`, Philippine midnight, so the time part is `16:00:00Z` of the previous UTC day) and `null` for `all`; `margin` is a fraction (`0.2797`, not `28`); `weekly` returns 400 with the error on `period` ("Period must be today, 7d, month or all.") | |
| SL6 | **Periods are Philippine time.** Find the sale id (`SELECT "Id", "Status", "SoldAt" FROM "Sales"` in `psql -d medical_depot`) and move its time: `UPDATE "Sales" SET "SoldAt" = (date_trunc('day', now() AT TIME ZONE 'Asia/Manila') AT TIME ZONE 'Asia/Manila') WHERE "Id" = '<id>'`, reload the Dashboard and press each period. Repeat with that value minus `interval '1 second'`, then with `now() - interval '6 days'`, `now() - interval '8 days'` and `now() - interval '40 days'`. Finally set `SoldAt` back to `now()` | Philippine midnight today is inside **Today**; one second earlier is outside Today but inside **7 days**. The Philippine day six days ago is inside 7 days and eight days ago is outside it. **This month** includes only a time on or after midnight of the 1st of the current Philippine month (use `date_trunc('month', ...)` in the same way to check the boundary); a time 40 days ago appears only under **All time** (a Revenue of ₱0.00 and Sales 0 in the other periods) | |
| SL7 | **Shortage.** Open Buyer B (Pulse Oximeter ×5) and click **Mark as sold** | The quantity box says `5` and a hint "Only 3 on hand." appears under it; **Record sale** stays enabled. Clicking it shows a red alert "Not enough stock for Fingertip Pulse Oximeter. On hand: 3." and the dialog stays open. Nothing was recorded: the oximeter stock is still 3 and the row has no Sold badge. Change the quantity to `3`: the hint disappears; **Record sale** now succeeds and the oximeter's stock is 0 (a "−3 Sold" entry) | |
| SL8 | **Dropped line and validation.** Open Buyer C (Ibuprofen ×2, Alcohol ×1) and click Mark as sold. Type `1.5`, `abc`, blank and `1000` as a quantity, then `-1`, `1.234` and blank as a unit price (one at a time) | Each bad quantity shows "Enter a whole number from 0 to 999." and each bad price "Enter a price of 0 or more with at most 2 decimals." under its box, and **Record sale** is disabled while any box is invalid. A price of `0` is accepted. Set **both** quantities to `0`: Record sale is disabled (at least one item must be sold) | |
| SL9 | Set the Ibuprofen quantity to `0`, leave the Alcohol line and Record sale | The sale lists only "1 × Isopropyl Alcohol 70% 500ml": the Ibuprofen line (quantity 0, the customer did not buy it) is dropped. Ibuprofen stock is unchanged (30 on a fresh database) and the alcohol stock is 1 lower | |
| SL10 | **Already sold.** Open Buyer D in two browser windows and click **Mark as sold** in both (do not record yet). Record the sale in the first window, then click **Record sale** in the second | The second window shows a red alert "This inquiry is already sold." and nothing more is recorded: Paracetamol stock fell by 1, once. After you close that dialog the row shows the Sold badge (it refreshes by itself) | |
| SL11 | **Any status can be sold.** Open Juan Dela Cruz (Contacted, Amoxicillin ×2) and Mark as sold; on Buyer E click **Close**, then **Mark as sold** | Both sales record; both inquiries end **Closed** with a Sold badge. A closed inquiry whose customer pays later can still be recorded | |
| SL12 | **Void.** As Owner, on Buyer A's sold row click **Void sale** | A dialog "Void sale" asks for a **Reason**; the Void sale button is disabled while the box is empty or only spaces. Enter `Customer cancelled the order` and confirm: the dialog closes; the row loses the Sold badge and the sale details and is a plain **Closed** inquiry again with **Reopen** and **Mark as sold** available. Stock is back up by 8 and 1 (the monitor is 14 again; Paracetamol is 399, because Buyer D's sale of 1 still stands) and the history shows the original "−8 Sold" **and** a new "+8 Returned" entry (note "Void of sale of inquiry" plus the same 8 characters); the ledger entries are never edited. On the Dashboard Revenue, Profit and Sales drop by exactly that sale's amounts and Units on hand and Inventory value go back up | |
| SL13 | **Void twice.** In a second window that still shows Buyer A's old Sold row (do not reload it), click **Void sale** and confirm with any reason | A red alert "This sale is already voided." and the row refreshes to the voided state; nothing changes in stock | |
| SL14 | **Reopen is refused while sold.** Look at Juan Dela Cruz's sold row, then (dev tools, as Owner) call `PUT /api/admin/inquiries/<id>/status` with `{"status":"New"}` and `PUT /api/admin/inquiries/status` with `{"ids":["<id>"],"status":"Contacted"}`; then call the first with `{"status":"Closed"}` | The row shows no Reopen or Close button (only the sale details). Both calls return 409: "Void the sale before reopening this inquiry." and "1 of the selected inquiries are sold. Void their sales before reopening."; the inquiry stays Closed (a bulk call that mixes a sold and an unsold inquiry changes **neither**). Setting it to Closed again is accepted | |
| SL15 | **Reopen and sell again after a void.** On Buyer A (voided in SL12) click **Reopen** | It goes back to New (allowed: the sale is voided). Click **Mark as sold**, record it again (quantity `10`): a new sale appears with a Sold badge, Paracetamol stock falls by 10, and the Dashboard counts the new sale only (the voided one never comes back). Void it again and **Mark as sold** once more (the row is Closed, so the action is offered directly) to confirm a voided inquiry can be sold any number of times, one completed sale at a time | |
| SL16 | **Permission split: Staff.** Sign in as `staff` (Products, Inquiries only) and open Inquiries; on a sold row look for **Void sale**; send a new inquiry from the shop, mark it as sold and watch the network tab; open `/admin/dashboard`; call `GET /api/admin/sales/summary` and `POST /api/admin/sales/<sale id>/void` (the sale id is in the response to recording the sale) | Staff sees **Mark as sold** on unsold rows and can record a sale (the "Sold by" shows the staff member's name). Nowhere in the sale-draft, sale or inquiries responses is there a cost, unit cost or profit field. A sold row has **no Void sale** button. `/admin/dashboard` shows "Access denied" (Staff has no Dashboard) and both API calls return 403. The sidebar has no Sales item (Sales has no page of its own) | |
| SL17 | **Permission split: Owner, Investor.** As Owner check the Dashboard and a sold row; as Investor open the Dashboard and call `GET /api/admin/sales/summary` | Owner sees the Sales cards and **Void sale**. Investor sees the stock tiles and low-stock list but **no Sales section**, and the summary call returns 403 (Investor does not hold Sales) | |
| SL18 | **Roles page.** As SuperAdmin open Roles, select Owner, Staff and Investor in turn; then select Staff, tick **Sales** and **Save**; as Staff (already signed in, reload only) look at a sold row; repeat with Investor ticking Sales and opening the Dashboard; finally untick both and Save | Sales is the fourth row of the checklist (after Inquiries, before Reports) with the description "Void sales and see revenue and profit." and no SuperAdmin-only pill. Owner has it ticked; Staff and Investor do not. With Sales granted, Staff sees **Void sale** on sold rows without signing in again (Staff has no Dashboard, so no cards), and Investor's Dashboard gains the Sales section (Investor still cannot open Inquiries, so no Mark as sold or Void). After you remove the grants both go away again | |
| SL19 | **Mobile.** At 375 px open Inquiries, Mark as sold on an unsold inquiry with two products, then the Owner Dashboard | The dialog fits the screen; every input and button is at least 44 px tall and reachable, the line totals and the total are visible and the page behind does not scroll. The sale details wrap without sideways scrolling. On the Dashboard the three Sales cards stack and the four period buttons wrap onto more than one line if needed | |

### 2.8c Inquiry follow-up (Staff, Owner, Investor) — S13

Notes and a follow-up date on an inquiry, so a lead does not go quiet. It needs only the **Inquiries** module; the dashboard card needs **Dashboard**. A date is a calendar day in **Philippine time**; an inquiry is **due** when its date is today or earlier and it is not Closed. (Case ids FU1 to FU12 because S13 is the scenario in section 1.)

**Setup.** Start from the fresh database with the demo data. In the shop (signed out) send three inquiries with one product each, so you have open rows to work on:

| Inquiry | Customer name | Phone |
|---|---|---|
| A | `Follow Buyer A` | `0917 555 0001` |
| B | `Follow Buyer B` | `0917 555 0002` |
| C | `Follow Buyer C` | `0917 555 0003` |

Sign in as **Staff** (create it in S4 if needed) and open Inquiries (the three are New, one customer each; untick **Group by customer** for a flat list if you prefer). Cases that move a date into the past use psql (`psql -d medical_depot`): `UPDATE "Inquiries" SET "FollowUpOn" = (now() AT TIME ZONE 'Asia/Manila')::date - 3 WHERE "CustomerName" = 'Follow Buyer A'` (use `- 0` for today, and reload the page afterwards).

| ID | Steps | Expect | Result |
|---|---|---|---|
| FU1 | **Notes.** On Follow Buyer A click **Notes (0)**. The panel says "No notes yet." Type `Called, no answer` and click **Add note**; add a second, `Will call back Friday`. Add a note with only spaces. Then click **Notes (2)** again to collapse it | Each note appears at once, newest first, with your name and the date and time, and the button reads **Notes (1)**, then **Notes (2)**; the box empties after each save and keeps the cursor, so the next note can be typed straight away. Add note is disabled while the box is blank or only spaces. A note can be typed up to 1000 characters and no further. There is no way to edit or delete a note. Notes stay after a page reload. Collapsing hides the panel without losing anything. With more than about four notes the history scrolls inside its own box instead of lengthening the page, with the Add note button beside the text box | |
| FU2 | **Set, change, clear.** On Follow Buyer A (shows "No follow-up set") click **Set follow-up**, pick a date three days from today and **Save**. Then click **Change**, pick five days from today, **Save**. Then **Change** and **Clear** | The form opens with a "Follow-up date" box, **Save** (disabled until a date is picked), **Cancel**; **Clear** appears only when a date is already set. After Save the row reads "Follow up" and the date (for example "Follow up Mon, Dec 21"), the button becomes **Change**, and no badge shows (the date is in the future). The second save replaces the date. After **Clear** the row reads "No follow-up set" again. **Cancel** closes the form and changes nothing. A reload shows the saved state | |
| FU3 | **A past date cannot be picked.** Click **Set follow-up** on Follow Buyer B: a calendar opens in the app's own teal styling with today ringed. Try to click yesterday and a day more than a year ahead (page forward with the **›** arrow); try the arrow keys from today. In the current month the **‹** arrow is dimmed. Then optionally, with dev tools, `PUT /api/admin/inquiries/{id}/follow-up` with yesterday's date | Days before today and beyond a year are greyed out and do nothing when clicked; the arrow keys stop at today and **‹** is disabled in the current month. Picking today itself is accepted. The direct API call is refused with "Pick today or a later date." (and "Pick a date within a year." for a far date), so the rule holds even without the calendar | |
| FU4 | **Badges.** Give Follow Buyer A a date three days ago and Follow Buyer B today's date (psql, see Setup), and leave Follow Buyer C unset. Reload Inquiries | A shows "Follow up" and its date with a red **Overdue** badge, B shows its date with a neutral **Due today** badge, C shows "No follow-up set" and no badge. Setting a date three days from now through the form shows neither badge. Click **Change** on A (overdue): the date box opens blank and **Save** stays disabled until a date is picked, while **Clear** works; on B (today) the box shows today's date | |
| FU5 | **The chip and its count.** With A overdue and B due today, look at the status chips, then click **Follow-up due (2)**. Then click **Close** on A, and set a date on C for tomorrow and later change it to today | The chip reads **Follow-up due (2)** (just "Follow-up due" for an instant while it loads). Clicking it shows it pressed (and **New** and **All** not pressed) and lists A and B, oldest date first in the flat view, whatever their status (move B to Contacted first to see it stay). Tomorrow's date on C does not change the count. After **Close** on A the count drops to 1 without a reload; changing C's date to today raises it to 2. Clicking **New** (or any other chip) turns the due filter off and shows that status again | |
| FU6 | **Closing clears the date.** Give Follow Buyer C a date (tomorrow), then click **Close** on it, then open the **Closed** chip | The Closed row shows **no** follow-up line and no Set follow-up button, but still has **Notes**. The due count does not include it. Marking an inquiry **Contacted** instead keeps its date | |
| FU7 | **Recording a sale clears it.** Give Follow Buyer B a date for today, click **Mark as sold** and **Record sale** | The row shows the Sold badge and no follow-up line, the **Follow-up due** count drops by one. As Owner, the Dashboard's **Follow-ups due** is one lower too (reload it; Staff has no Dashboard) | |
| FU8 | **Reopening does not restore it.** Click **Reopen** on the Closed Follow Buyer C from FU6 (and on Follow Buyer B once its sale is voided by the Owner) | It goes back to New with "No follow-up set": the old date does not come back. Set a new one and it behaves as in FU2. (The server refuses a date on a Closed inquiry: dev tools, `PUT /api/admin/inquiries/<id>/follow-up` with `{"followUpOn":"<tomorrow>"}` on a Closed one answers 409 "A closed inquiry has no follow-up.") | |
| FU9 | **Dashboard card (Owner).** Sign in as Owner and make sure two open inquiries are due (set dates as in FU4). Open the Dashboard, then click **View** in the Follow-ups due card | The **Follow-ups due** card sits right after **Open inquiries** and shows `2` with a **View** link. View opens Inquiries already on the **Follow-up due** chip (pressed, listing the two due inquiries, not New). With nothing due the card shows `0` and **no** View link. After you set or clear a date on the Inquiries page and go back to the Dashboard the number matches the chip | |
| FU10 | **Staff does all of it.** As Staff repeat FU1, FU2, FU3, FU5 and FU6 on your own rows, then open `/admin/dashboard` | Every note and follow-up action works exactly as for Owner (Staff holds Inquiries by default). The Dashboard shows "Access denied" (Staff has no Dashboard), so the card and its View link never appear; the chip is the way in | |
| FU11 | **Investor sees none of it.** As Investor open `/admin/inquiries` and then the Dashboard; call `GET /api/admin/inquiries/follow-up-count` (dev tools, same `Authorization` header as the app) | Inquiries shows "Access denied" and the API call returns 403, so there are no notes, follow-up controls or chip. The Dashboard still shows the **Follow-ups due** number with the other figures but **no View link** (Investor has no Inquiries). Granting Investor Inquiries on the Roles page makes the View link appear after reloading the Dashboard (no new sign-in) | |
| FU12 | **Address and views.** Open `/admin/inquiries?followUp=due` directly (as Staff), then untick **Group by customer**, then tick it again; open `/admin/inquiries?followUp=nonsense`; at 375 px open Inquiries and set a date and add a note | The page opens on **Follow-up due** (pressed, **New** not pressed) in both the grouped and flat views, listing only due inquiries, and the address bar does not change as you click chips. An unknown value opens the normal New view. At 375 px the follow-up line, its form (date box, Save, Clear, Cancel) and the notes panel wrap without sideways scrolling and every button is at least 44 px tall | |

### 2.8d Audit log (Owner, SuperAdmin, then Staff and a custom role) — S14

The Audit log is an append-only record of who did what and when, with before and after values. It needs the **Audit log** module (Owner and SuperAdmin by default; the Roles page can grant it to any role). It is read-only: the page changes nothing. Times on the page are in **your own time zone**; the **From** and **To** day filters are **Philippine calendar days**. (Case ids AU1 to AU12 because S14 is the scenario in section 1.)

**Setup.** Section 2.8d must run on its **own fresh database**: the demo data plus the Staff and Investor accounts from S4 (`staff` / `Staff#12345`, `investor` / `Invest#12345`) and nothing else (AU4 "400 on a fresh database" and AU7 need that state, so do not run it after the other scenarios on the same database). The cases build on each other, so run them in order as **Owner** unless a case says otherwise; each one leaves its entries for AU9 (filters and paging need more than 25 entries, which AU1 to AU8 produce). Every entry reads exactly as quoted below; the person on each row is the name shown in the sidebar of whoever did it. Case AU8 locks the `staff` account and AU5 creates the account `audittester`; AU10 creates a custom role. In these cases **Details** is the ellipsis button (`⋯`, tooltip "Show details", accessible name "Details for …") at the right end of an entry's row; it appears only on entries that have something to show. The cases quote the newest entries, so read from the top. Put everything back to the defaults when you finish (AU10 lists the clean-up).

| ID | Steps | Expect | Result |
|---|---|---|---|
| AU1 | **The page and who sees it.** Sign in as Owner and look at the sidebar, then click **Audit log**. Then sign in as SuperAdmin, then as Staff, then as Investor; as Staff and Investor type `/admin/audit` in the address bar and (dev tools) call `GET /api/admin/audit`. Signed out, call it once more | Owner's sidebar ends with **Audit log**, after Users (SuperAdmin's ends Users, System Config, Roles, Audit log). The page has the heading "Audit log" and a filter bar with **From**, **To** (each shows "Pick a date"), **Role** (All roles), **User** (All users), **Area** (All areas) and a search box labelled "Search the log" with the hint "Summary, item or user". Below it the entries as a table (Audited On, Area, Details, By), **newest first**: the top one is "Signed in" by you (area badge **Sign in**), a moment ago, with the time in your time zone. Staff and Investor have no Audit log link, `/admin/audit` shows "Access denied" and the API call returns 403; signed out it returns 401. SuperAdmin sees the page too and lists the same entries | |
| AU2 | **A sale and its void.** Owner → Inquiries → **Maria Santos** (New; blood-pressure monitor ×1, thermometer ×1) → **Mark as sold** → **Record sale** without changing anything (total ₱2,800.00). Then **Void sale** with the reason `Customer cancelled the order`. Open **Audit log** and type `Maria` in the search box | Two entries, newest first, both with the area badge **Sales** and your name: `Voided the sale to Maria Santos: Customer cancelled the order` and `Recorded a sale of ₱2,800.00 to Maria Santos`. Neither has a **Details** button (a sale has no before and after fields). The stock the sale took and gave back has **no** separate `Received`/`Sold` entry: the sale's own entry covers it (choose Area **Stock** with the search `Maria`: "No entries match."). A refused sale (SL7: more than the stock on hand) leaves no entry | |
| AU3 | **A product edit with before and after.** Products → **Paracetamol 500mg Tablet** → change **Retail price (PHP)** from `4.50` to `5.00` and **Reorder level** from `50` to `60` → **Save product** ("Saved."). Open the Audit log, find the entry and click **Details**. Back on the product, click **Save product** again without any change; then put the price and reorder level back (`4.50`, `50`) and save. Finally create a product `Audit Glucometer` (as P5, SKU `AUD-001`) and a new category on its form (as P10) | `Edited product Paracetamol 500mg Tablet`, area **Products**, with a **Details** button. Its table has exactly two rows: **Price** `₱4.50` → `₱5.00` and **Reorder level** `50` → `60` (headings Field, Before, After). The save with no change adds **no** entry. Putting the values back adds a second `Edited product Paracetamol 500mg Tablet` entry (`₱5.00` → `₱4.50`, `60` → `50`) and the first entry keeps its original values (entries are never changed). The new product gives `Created product Audit Glucometer` and the category `Created category {name}`, both area **Products** | |
| AU4 | **Stock movements.** Products → Paracetamol → Stock panel; note the stock on hand (N, 400 on a fresh database). Record **Received**, quantity `20`, note `Audit check`; then **Sold**, quantity `3`; then **Adjustment**, direction **Decrease**, quantity `1`. Then try **Sold** with a quantity larger than the stock. Open the Audit log with the area **Stock** | Three entries (newest first), area **Stock**: `Adjustment: -1 × Paracetamol 500mg Tablet`, `Sold: -3 × Paracetamol 500mg Tablet`, `Received: +20 × Paracetamol 500mg Tablet`. Each **Details** shows one row, **Stock on hand**: N → N+20, N+20 → N+17, N+17 → N+16. The refused movement (ST3) leaves **no** entry | |
| AU5 | **Users, and the password never appears.** Owner → Users → **Add user**: Full name `Audit Tester`, username `audittester`, password `Audit#12345`, role **Staff**. Then **Edit** it: Full name `Audit Tester Two`, role **Investor**, Save. Then **Reset password** to `Audit#54321`. Then untick **Active** and Save (and tick it again). In the Audit log search for `Audit#`, `12345` and `54321`; open every Details of these entries; in dev tools open the `GET /api/admin/audit` response and look for the passwords | `Created account audittester (Staff)`; `Edited account audittester` with **Full name** `Audit Tester` → `Audit Tester Two` and **Role** `Staff` → `Investor`; `Reset the password of audittester` (no **Details**: it carries no secret); `Edited account audittester` with **Active** `Yes` → `No`, and later `No` → `Yes`. All are area **Users**, by you. The searches for the passwords answer "No entries match." and neither the page, any Details table nor the JSON contains either password (or any hash or token). An edit that changes nothing (open **Edit** and Save at once) adds no entry | |
| AU6 | **Roles and settings (SuperAdmin).** Sign in as SuperAdmin → Roles: select **Staff**, tick **Reports**; select **Investor**, tick **Inquiries**; **Save** ("Saved 2 roles."). Untick both and Save again. Then **Add role** `Auditor` and **Delete** it. Then System Config: change `dashboard_low_stock_list_size` to `5` and save; add the setting `Audit_Demo` with Value `visible`; change that Value to `visible2` and save; edit only a Remarks and save; put `dashboard_low_stock_list_size` back to `10`. Read the log | After the first save, **two** entries (one per role, either order), area **Roles**: `Changed access for Staff` (**Details**: **Reports** `Not allowed` → `Allowed`) and `Changed access for Investor` (**Inquiries** `Not allowed` → `Allowed`); after the second save two more with the values reversed. `Created role Auditor` and `Deleted role Auditor` (no Details). In Settings: `Changed setting dashboard_low_stock_list_size` (**Value** `10` → `5`, later `5` → `10`), `Added setting audit_demo` (the name is lower-cased) and `Changed setting audit_demo` (**Value** `visible` → `visible2`, shown in clear text: this is why a secret must never be kept in a custom setting). The Remarks-only save adds **no** entry (settings cannot be deleted, so `audit_demo` stays) | |
| AU7 | **Inquiry actions.** As Owner open Inquiries (flat list) → **Juan Dela Cruz** (Contacted). **Set follow-up** to three days from today (**Save**), **Change** it to five days from today (and **Save** the same date once more), then **Clear**. Set a date again and click **Close**. Click **Reopen**. Open **Notes** and add `Called, no answer`. Then submit two inquiries from the shop (signed out) as `Bulk Buyer` with the same phone number, and back in the grouped Inquiries list click **Mark all new as contacted** on that customer. In the Audit log search `Juan`, then `no answer`, then `Bulk` | Newest first, area **Inquiries**: (1) `Added a note to Juan Dela Cruz's inquiry` (no **Details**, and searching `no answer` finds **nothing**: the note's text is never copied); (2) `Marked Juan Dela Cruz's inquiry as New` (**Status** `Closed` → `New`); (3) `Marked Juan Dela Cruz's inquiry as Closed` (**Status** `Contacted` → `Closed`; there is **no** extra "cleared" entry, although closing cleared the date); (4) `Set a follow-up for Juan Dela Cruz on {day}` for the date you set again (**Follow-up date** `none` → that date); (5) `Cleared the follow-up for Juan Dela Cruz` (**Follow-up date** the second date → `none`); (6) `Set a follow-up for Juan Dela Cruz on {day}` for the second date (the first date → the second); (7) `Set a follow-up for Juan Dela Cruz on {day}` for the first date (`none` → the first). `{day}` reads as on the Inquiries row, e.g. `Mon, Dec 21`; the Details dates are `yyyy-MM-dd`. Saving a date that is already set adds no entry. The bulk action is **one** entry, `Marked 2 inquiries as Contacted: Bulk Buyer` (the name once; a bulk change that changes just one inquiry reads `Marked 1 inquiry as Contacted: {name}`). Submitting the two inquiries from the shop left **no** entry of its own (a customer has no account; the staff actions on the inquiry are the record) | |
| AU8 | **Sign-ins.** Sign out. On the sign-in page: (1) sign in as `staff` / `Staff#12345`; sign out; (2) sign in as `staff` with the wrong password `Wrong#12345`; (3) sign in as `nobody` with the password `Wrong#12345`; (4) sign in as `staff` with the wrong password twice more (the third failure in a row locks it), then once more with the **right** password. Sign in as Owner and open the Audit log; click **Details** on a sign-in entry; search `Wrong#`. Then, as SuperAdmin, Users → **Edit** `staff` → **Unlock account** | Area badge **Sign in**, strictly newest first (below your own fresh `Signed in` as Owner): (a) `Account locked after failed sign-ins: "staff"` (the later right-password attempt: it is recorded on every attempt against a locked account), (b) `Account locked after failed sign-ins: "staff"` (the third wrong password), (c) `Failed sign-in for "staff"` (the first of the two extra wrong passwords), (d) `Failed sign-in for "nobody"`, (e) `Failed sign-in for "staff"` (the first wrong password) and (f) `Signed in` by Staff, the oldest of the six. The person on every failure row reads `Unknown ("staff")` / `Unknown ("nobody")`: a failed sign-in never has a person (the actor is empty), not even a signed-in caller who happened to send the request; the successful one shows Staff's name. **Details** shows **Username** (the name that was typed, trimmed; `staff` on the successful one too) and **IP address** (your machine's, on localhost typically `::1` or `127.0.0.1`). The wrong password appears nowhere: `Wrong#` finds "No entries match." After the unlock, `Unlocked account staff` (area **Users**, by SuperAdmin); an unlock of an account that is not locked records nothing. (Dev tools: `POST /api/auth/login` with a 150-character username records only its first 100 characters.) | |
| AU9 | **Filters, search and paging.** Owner → Audit log with more than 25 entries. (1) Look at the bottom of the list, click **Next**, then **Previous**. (2) Open **User** and pick yourself, then **All users**; open **Role** and pick `Staff` (only the users who hold it are then listed in **User**), then pick a user (**Role** then offers only that user's role), then **All roles** and **All users**. (3) Pick **Area** `Sales`, then `Sign in`, then `Stock`, then **All areas**. (4) Pick **From** today, then **To** today (open the calendar: days after today are greyed out; **To** cannot be before **From**); click the **×** (Clear) button beside each. (5) Search `maria`, `PARACETAMOL`, a person's name, `zzzz`, `%`, `audit_demo` and `audit%demo`. (6) Combine Area `Stock` with the search `Received`. (7) Optional, on a throw-away database: `UPDATE "AuditEntries" SET "At" = (date_trunc('day', now() AT TIME ZONE 'Asia/Manila') AT TIME ZONE 'Asia/Manila') - interval '1 second' WHERE "Id" = (SELECT "Id" FROM "AuditEntries" WHERE "Action" = 'category.created' ORDER BY "At" DESC LIMIT 1)` (the last second of yesterday, Philippine time), then set **From** and **To** to yesterday, and then **From** to today. (8) Dev tools: `GET /api/admin/audit?from=2026-13-01`, `?to=tomorrow`, `?area=Nope`, `?pageSize=1000` and `?page=0` | (1) A page holds 25 entries; **Previous** / "Page 1 of N" / **Next** appear only when there is more than one page, **Previous** is disabled on page 1 and the entries on page 2 are older than the last one on page 1. (2) Only your own entries; **User** lists everyone who appears in the log, once each by name (failed sign-ins have no account, so no filter shows them, and a role filter leaves them out). **Role** lists the roles those accounts hold; a role filter shows the entries of accounts that hold that role now. (3) Only that area's entries (the options read All areas, Sales, Stock, Products, Users, Roles, Settings, Inquiries, Sign in). (4) Only today's entries; the **×** (Clear) button appears only once a day is chosen. (5) Case-insensitive matches on the summary, the item or the person's name, and "No entries match." for `zzzz`. `%` and `_` are searched literally, not as wildcards: `%` lists only entries whose text contains a percent sign ("No entries match." if none does), `audit_demo` finds the two `audit_demo` setting entries, and `audit%demo` and `audit-demo` find nothing. (6) Both conditions apply. Every change of a filter or the search (it is sent a moment after you stop typing) goes back to page 1. (7) With **From** and **To** both yesterday the moved entry is listed (and only entries of that day); with **From** today it is not: days are Philippine days, both ends inclusive, so the whole of the **To** day counts. (8) 400 problems keyed `from` ("Date is invalid."), `to` ("Date is invalid."), `area` ("Area is invalid."), and `?role=Nope` gives `role` ("Role is invalid."); a page size above 100 is cut to 100 and page 0 becomes page 1 (200). The filter bar has no "clear all" button: set each filter back to its empty choice | |
| AU10 | **Granting the Audit log.** (A) Sign in as `staff` in a second browser profile and stay on Products. As SuperAdmin open Roles: the **Audit log** row (description "Who did what, and when.") is ticked for Owner and SuperAdmin, unticked for Staff and Investor and has no SuperAdmin-only pill. Tick it for **Staff** and Save. As Staff **reload** the page (do not sign in again). (B) As SuperAdmin add the role `Auditor`, tick only **Audit log** and Save; as Owner create `auditor1` / `Auditor#12345` on role Auditor; sign in as `auditor1`. (C) As SuperAdmin untick Audit log for Staff and for Auditor and Save; as Staff and as `auditor1` reload. (D) Clean up: move `auditor1` to Staff (Users, Edit), delete the role Auditor, and give Staff back Products and Inquiries only; `audittester` and the setting `audit_demo` may stay | (A) After the reload Staff's sidebar ends with **Audit log**, `/admin/audit` opens and lists the entries and `GET /api/admin/audit` returns 200 (before the reload and before the grant it was 403). (B) `auditor1` lands directly on the Audit log (the only module) and sees only that link. (C) The link is gone after the reload, `/admin/audit` shows "Access denied" and the API call returns 403; `auditor1`, who now has no module, sees "No access yet". The log shows the grants: `Changed access for Staff` with **Audit log** `Not allowed` → `Allowed` and back, and for Auditor | |
| AU11 | **Phone width.** At 375 px (and once at 320 px) as Owner open the Menu drawer → **Audit log**, open one entry's **Details** (an `Edited product` entry), then one sign-in entry's. Open the **From** calendar | The drawer lists Audit log. The filter fields stack one under another at full width; each entry is its own card (time and area badge, the summary, then the user and the **Details** button); the open Details shows the before and after as stacked rows (the field name, then **Before** and **After** with their labels above each value) and, for a sign-in, **Username** and **IP address**. Long summaries (a bulk status change) wrap. **Previous** and **Next** are reachable. The page never scrolls sideways, and every button, select, search box and calendar day is at least 44 px tall | |
| AU12 | **It changes nothing.** On the Audit log look for anything that edits or deletes: tick boxes, Edit, Delete, Clear log, export. Then (dev tools, signed in as Owner) send `POST`, `PUT`, `PATCH` and `DELETE` to `/api/admin/audit` and to `/api/admin/audit/<an entry id>`. Edit a product that already has an entry (AU3) and read the old entry again | Apart from the filters, **Clear** next to a chosen day, **Previous** / **Next** and **Details** the page has no control; there is no way to edit, delete, purge or export entries. Every write call is refused (404 or 405) and the log still has every entry. The earlier entry shows exactly the values it was written with | |

### 2.9 Investor (read-only) — S6

Sign out, sign in as **Investor**.

| ID | Steps | Expect | Result |
|---|---|---|---|
| R1 | Sign in as Investor | Lands on the **Dashboard**; the sidebar shows Dashboard and Reports only (no Products, Inquiries, Users), then View shop and Sign out | |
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
| X1 | As Staff, open `/admin/dashboard`, `/admin/users`, `/admin/system-config` and `/admin/roles` | Access denied for all four | |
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
| M6 | Admin at 375 px and 320 px, as SuperAdmin: look at the top bar | Slim bar with "Medical Depot Admin" and a **Menu** button (no sidebar, no horizontal scroll). The Menu button is announced as collapsed | |
| M7 | Tap **Menu** (as SuperAdmin) | A drawer slides in from the left (not wider than about 85% of the screen) over a dimmed backdrop, with Dashboard, Products, Inquiries, Reports, Users, System Config, Roles, Audit log, View shop, your name and role, Sign out and a **Close menu** button. Focus is on the first link; the page behind does not scroll; Tab and Shift+Tab stay inside the drawer | |
| M8 | With the drawer open press **Escape** (keyboard), tap the dimmed backdrop, tap **Close menu**, tap **Menu** again | Each closes the drawer, focus returns to the Menu button and the page scrolls again | |
| M9 | Open the drawer and tap a link (also try the link of the page you are already on) | The drawer closes and you land on that page; the current page link is highlighted | |
| M10 | Closed drawer, keyboard only: Tab from the Menu button | Focus goes straight to the page content; no hidden drawer link takes focus | |
| M11 | Owner (6 links), Staff (2 links) and Investor (2 links) at 320 px | Same Menu button and drawer layout as SuperAdmin, just fewer links | |
| M12 | Desktop (900 px or wider), every role in turn (SuperAdmin, Owner, Staff, Investor) | A fixed ~232 px sidebar is on the **left** for every role (never a top nav, no Menu button): role-filtered links, a divider, View shop, your name and role and Sign out at the bottom. The current page link is highlighted; hover and keyboard focus are visible; links are at least 44 px tall; the content to its right keeps a max width of about 1100 px. Narrow the window below 900 px and the sidebar becomes the Menu drawer | |

---

## 3. Known limits (don't log as bugs)

- The Users page offers Staff, Investor and the custom roles within your own access; there is no screen to create Owner or SuperAdmin accounts. The four built-in roles cannot be deleted. Nobody can change their own account there (there is no "change my own password" yet).
- Role grants are cached per API process: with several instances a change reaches the others only after a restart. The menu of an already-open page updates on the next page load (or straight away for the signed-in user who saved a change to their own role).
- Custom (added) settings are only stored: nothing reads them yet. Settings cannot be deleted. The cache is per API process, so with several instances a change reaches the others only after a restart.
- No payments, online ordering, images upload or batches/expiry (later phases). A sale only records a payment made outside the app: there is no receipt upload, partial refund, discount field (an edited unit price is the discount), walk-in sale without an inquiry, or sales list page.
- Inquiry status can move freely (New ⇄ Contacted ⇄ Closed) by design, except that an inquiry with a completed sale cannot be reopened until the sale is voided (a voided inquiry stays Closed).
- If the API runs behind a proxy without `ForwardedHeaders__Enabled=true`, every visitor shares one rate-limit bucket (not relevant on localhost).
- A locked account stays locked until a SuperAdmin unlocks it (SuperAdmin accounts: 15 minutes); the login limiter slows but cannot stop someone from locking a known username.
- **Audit log.** Entries are append-only and kept forever (no edit, delete, purge or export), and the log starts empty when it is installed: nothing from before is added. A customer's public inquiry submission is not recorded (no signed-in person). A failed sign-in stores the username that was typed (at most 100 characters) and the address, never the password. A custom (free-text) system setting is shown with its value before and after in clear text, so never keep a secret in one. Times on the page are in the viewer's time zone while the From and To day filters are Philippine calendar days. If saving an entry for an account, role or sign-in action fails, the action still stands (the failure is logged); for the other actions the change and its entry are saved together or not at all.

## 4. Sign-off

| Area | Passed | Failed | Notes |
|---|---|---|---|
| Public shop (C, Q, L) | | | |
| Staff tools (P, ST, I) | | | |
| Sales (SL) | | | |
| Inquiry follow-up (FU) | | | |
| Audit log (AU) | | | |
| Auth, roles, users (A, U, R, X) | | | |
| Roles & access (RB, CR) | | | |
| System Config (G) | | | |
| Dashboard (D) | | | |
| Mobile (M) | | | |

Tester: ________________  Date: ____________  Build: `git rev-parse --short HEAD`
