# Inquiry Follow-up Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Staff can keep notes on an inquiry and set a call-back date, and see which inquiries are due, on the Inquiries page and the dashboard.

**Architecture:** One new table (`InquiryNotes`) and one new column (`Inquiries.FollowUpOn`, a `date`) behind the existing `inquiries` permission. Two commands (add note, set follow-up), one count query, a `followUp=due` filter on both inquiry lists, and a dashboard count. The front end extends the `inquiries` slice (row controls, notes panel, a fifth filter chip) and the dashboard.

**Tech Stack:** ASP.NET Core .NET 10, EF Core, PostgreSQL, xUnit (real database via `ApiFactory`); React 19, TypeScript, Vite, TanStack Query, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-16-inquiry-followup-design.md` (read it first; it is the authority, this plan only argues from it).

## Global Constraints

- Permission is the existing `inquiries` (Staff and Owner hold it by default). No new permission, no new role rule.
- Dates: `FollowUpOn` is a `DateOnly?` (PostgreSQL `date`), a **Philippine calendar day**. "Today" is `PhilippineTime.DateOf(clock.GetUtcNow())` (`Application/Reports/PhilippineTime.cs`), with the injected `TimeProvider`. Valid range: today up to **365 days** ahead. The wire format is `yyyy-MM-dd` (a string in JSON, both ways).
- Note text: trimmed, 1 to **1000** characters. Author name is copied at write time from `CurrentUser.Name`, falling back to `CurrentUser.Username`, then `"Unknown"` (see how `RecordSale` fills `Sale.SoldBy`). Author name column max 200.
- Messages (exact): `Note text is required.` / `Note must be 1000 characters or fewer.` / `Pick today or a later date.` / `Pick a date within a year.` / `Date is invalid.` / 409 `A closed inquiry has no follow-up.`
- Due = `FollowUpOn <= today` and `Status != Closed`. Closing an inquiry by any route (single status change, bulk status change, recording a sale) sets `FollowUpOn = null`. Reopen or Contacted never touch it.
- Lock order is unchanged: `db.LockInquiryAsync(id)` inside `db.BeginTransactionAsync()`, inquiry rows first (ascending id when several), then anything else.
- Architecture test: the Application project must not reference EF Core Relational (no `AsSplitQuery`, no raw SQL there).
- Npgsql refuses non-UTC `DateTimeOffset`; `DateOnly` is fine. The Api test host validates JWTs against the real clock, so tests are relative to the real "now" (insert past dates directly into the database when the API would refuse them).
- Front end: the `inquiries` slice may import only `auth`, `sales` and `shared` (ESLint `SLICES` already says so; do not widen it). The dashboard may not import `inquiries`: it links by route string only. The primary button class is `btn-primary`. `ApiError.message` carries a 409's problem title. `mockApi` throws on any unmocked request, so every test must mock every call the page makes. Money and dates use `@/shared/lib/format`.
- Commits end with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Never push.
- Do not reformat or rename unrelated code. Follow the nearest existing pattern (named per task below).

---

### Task 1: Model, migration, DTO, and closing clears the follow-up

**Files:**
- Modify: `backend/src/MedicalDepot.Domain/Inquiries/Inquiry.cs`, `backend/src/MedicalDepot.Application/Abstractions/IAppDbContext.cs`, `backend/src/MedicalDepot.Infrastructure/Persistence/AppDbContext.cs`, `backend/src/MedicalDepot.Application/Inquiries/InquiryDto.cs`, `backend/src/MedicalDepot.Application/Inquiries/InquiryQueries.cs` (`WithItemsAndSale`), `UpdateInquiryStatus.cs`, `UpdateInquiriesStatus.cs`, `backend/src/MedicalDepot.Application/Sales/RecordSale.cs`, `backend/tests/MedicalDepot.Application.Tests/Fakes.cs` (`FakeAppDbContext`)
- Create: `backend/src/MedicalDepot.Infrastructure/Persistence/Migrations/<timestamp>_AddInquiryFollowUp.cs` (generate with `dotnet ef migrations add AddInquiryFollowUp` from `backend`, as `AddSales` was; check the generated Up/Down)
- Test: `backend/tests/MedicalDepot.Api.Tests/InquiryFollowUpPersistenceTests.cs`, `backend/tests/MedicalDepot.Api.Tests/InquiryFollowUpCloseTests.cs`

**Interfaces:**
- Produces:
  - `Inquiry.FollowUpOn : DateOnly?`, `Inquiry.Notes : List<InquiryNote>`.
  - `class InquiryNote { Guid Id = Guid.NewGuid(); Guid InquiryId; string Text = ""; DateTimeOffset CreatedAt; string AuthorName = ""; }` in `MedicalDepot.Domain.Inquiries`.
  - `IAppDbContext.InquiryNotes : DbSet<InquiryNote>` (and on `AppDbContext`, and the fake).
  - `record InquiryNoteDto(Guid Id, string Text, DateTimeOffset CreatedAt, string AuthorName)` with `static From(InquiryNote)`, in `InquiryDto.cs`.
  - `InquiryDto` gains, after `Sale`: `DateOnly? FollowUpOn, List<InquiryNoteDto> Notes` (notes newest first: `CreatedAt` descending then `Id` descending). `InquiryDto.From(Inquiry)` fills them.
  - `WithItemsAndSale` also `Include`s `Notes`.
- Consumes: existing `Sale` mapping and `AddSales` migration as the pattern for the table, FK and index.

Mapping: `InquiryNotes` table, `Text` max 1000 required, `AuthorName` max 200 required, FK to `Inquiries` with cascade delete, index on (`InquiryId`, `CreatedAt`); `Inquiries.FollowUpOn` mapped to `date` with an index.

Behaviour: `UpdateInquiryStatus` (target Closed), `UpdateInquiriesStatus` (target Closed, every selected inquiry) and `RecordSale` (it already sets the inquiry Closed) set `FollowUpOn = null` in the same save. Nothing else changes.

- [ ] **Step 1: Write the failing tests.**
  - `InquiryFollowUpPersistenceTests`: an inquiry round-trips a `FollowUpOn` date and keeps it as a plain date (no time shift); notes round-trip with text, author, `CreatedAt`; deleting an inquiry deletes its notes; the Inquiries list endpoint JSON has `followUpOn: null` and `notes: []` for a fresh inquiry and shows a stored date and notes newest first (insert via `factory.WithDbAsync`).
  - `InquiryFollowUpCloseTests` (use the Sales test support to arrange an inquiry with a product and stock; mirror `SaleInquiryRulesTests`): closing via `PUT /{id}/status` clears the date; bulk `PUT /status` to Closed clears it for every selected inquiry; recording a sale clears it; moving to Contacted keeps it; reopening a closed inquiry leaves it null.
- [ ] **Step 2: Run them; expect a compile failure or red.** `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~InquiryFollowUp"`.
- [ ] **Step 3: Implement** the model, mapping, migration, DTO, include, and the three clearing lines. Add the new `DbSet` and `Notes`-aware members to `FakeAppDbContext` so the Application tests still build.
- [ ] **Step 4: Run the filtered tests, then the whole backend suite** (`dotnet test backend/MedicalDepot.slnx`). Also run a quick `dotnet ef migrations list` check or just confirm the migration file has Up and Down that mirror each other.
- [ ] **Step 5: Commit** `feat(inquiries): follow-up date and notes on the inquiry model, cleared when it closes`.

---

### Task 2: Add a note, set or clear the follow-up (commands and endpoints)

**Files:**
- Create: `backend/src/MedicalDepot.Application/Inquiries/AddInquiryNote.cs`, `backend/src/MedicalDepot.Application/Inquiries/SetInquiryFollowUp.cs`
- Modify: `backend/src/MedicalDepot.Application/DependencyInjection.cs`, `backend/src/MedicalDepot.Api/Endpoints/InquiryEndpoints.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/InquiryNoteTests.cs`, `backend/tests/MedicalDepot.Api.Tests/InquiryFollowUpTests.cs`

**Interfaces:**
- Consumes: Task 1 (`InquiryNote`, `Inquiry.FollowUpOn`, `InquiryNoteDto`, `InquiryDto.From`, `WithItemsAndSale`), `CurrentUser`, `claims.ToCurrentUser()` (see `RecordSaleHandler`), `PhilippineTime`, `ValidationErrors`, `Result<T>`.
- Produces:
  - `record AddInquiryNoteRequest(string? Text)`; `AddInquiryNote(IAppDbContext db, TimeProvider clock).ExecuteAsync(Guid id, AddInquiryNoteRequest request, CurrentUser by) : Task<Result<InquiryNoteDto>>`.
  - `record SetInquiryFollowUpRequest(string? FollowUpOn)`; `SetInquiryFollowUp(IAppDbContext db, TimeProvider clock).ExecuteAsync(Guid id, SetInquiryFollowUpRequest request) : Task<Result<InquiryDto>>`.
  - Routes (admin group, so `inquiries` permission): `POST /api/admin/inquiries/{id:guid}/notes` returns 201 JSON (no Location header, like the sale endpoint); `PUT /api/admin/inquiries/{id:guid}/follow-up` returns 200 with the inquiry.

Rules (exact, from the spec and Global Constraints): validate the body first and return all field errors (key `text`, key `followUpOn`), then 404 for an unknown inquiry. `SetInquiryFollowUp` parses `followUpOn` strictly as `yyyy-MM-dd` (`DateOnly.TryParseExact`, invariant culture); `null` or missing clears; a date before today is "Pick today or a later date."; a date after today + 365 days is "Pick a date within a year."; setting (not clearing) on a Closed inquiry is 409. Run it inside a transaction with `LockInquiryAsync` before reading, as `UpdateInquiryStatus` does. `AddInquiryNote` trims the text, uses `clock.GetUtcNow()` for `CreatedAt`, and needs no lock.

- [ ] **Step 1: Write the failing tests.**
  - `InquiryNoteTests`: add a note as Owner and as Staff (201, body fields, author name is the signed-in user's name), it then appears first in the inquiry list; two notes order newest first; text is trimmed; empty and whitespace-only 400 with `text` "Note text is required."; 1000 characters ok, 1001 400 "Note must be 1000 characters or fewer."; unknown inquiry 404; allowed on a Closed inquiry; anonymous 401; Investor 403.
  - `InquiryFollowUpTests`: set a future date (200, `followUpOn` echoes it in the returned inquiry and in the list); replace it; clear with `null` and with an empty body object; today is accepted; yesterday 400 "Pick today or a later date."; today + 366 days 400 "Pick a date within a year."; today + 365 accepted; "2026-13-40", "tomorrow", and "" give 400 "Date is invalid."; unknown inquiry 404; setting on a Closed inquiry 409 "A closed inquiry has no follow-up." while clearing on a Closed inquiry is 200; anonymous 401; Investor 403; a parallel close and set-follow-up never leave a Closed inquiry with a date (run both with `Task.WhenAll`, repeat a few times, assert the invariant; a probabilistic test, say so in a comment).
- [ ] **Step 2: Run them; expect red.**
- [ ] **Step 3: Implement** both handlers, register them in DI next to the other inquiry handlers, map the two routes.
- [ ] **Step 4: Run the filtered tests and the whole backend suite.**
- [ ] **Step 5: Commit** `feat(inquiries): add a note and set or clear the follow-up date`.

---

### Task 3: Due filter, due count and the dashboard count

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Inquiries/ListInquiries.cs` (`InquiryQuery` gains `bool FollowUpDue = false`), `ListInquiryCustomers.cs` (`InquiryCustomerQuery` gains `bool FollowUpDue = false`), `InquiryQueries.cs`, `backend/src/MedicalDepot.Api/Endpoints/InquiryEndpoints.cs`, `backend/src/MedicalDepot.Application/Dashboard/GetDashboardSummary.cs`, `backend/src/MedicalDepot.Application/DependencyInjection.cs`, existing dashboard tests that construct or pin `DashboardSummary`
- Create: `backend/src/MedicalDepot.Application/Inquiries/GetFollowUpCount.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/InquiryFollowUpDueTests.cs`; extend `DashboardTests.cs`
- Docs: `README.md` (an "Inquiry follow-up" section after Sales: behaviour, the API table from the spec, the upgrade note: one migration `AddInquiryFollowUp`, nothing seeded), `docs/architecture/backend.md` (Inquiries handlers and the date rule)

**Interfaces:**
- Consumes: Tasks 1 and 2.
- Produces:
  - `InquiryQueries.DueOn(IQueryable<Inquiry>, DateOnly today) : IQueryable<Inquiry>` (an extension: `FollowUpOn != null && FollowUpOn <= today && Status != Closed`), used by every due query so the definition lives once.
  - `GetFollowUpCount(IAppDbContext db, TimeProvider clock).ExecuteAsync() : Task<Result<FollowUpCountDto>>` with `record FollowUpCountDto(int Due)`.
  - `GET /api/admin/inquiries/follow-up-count` (admin group; register it before the `{id:guid}` routes) and the `followUp` query on `GET /api/admin/inquiries` and `GET /api/admin/inquiries/customers`: `followUp=due` (case-insensitive) sets `FollowUpDue`; any other value is ignored.
  - `DashboardSummary` gains `int FollowUpsDue` after `OpenInquiries` (same definition, `GetDashboardSummary` takes `TimeProvider`).

Ordering: with `FollowUpDue`, the flat list orders by `FollowUpOn` ascending then `CreatedAt` descending then `Id` descending. The grouped list keeps its existing customer order, and inside a customer only the due inquiries are returned (reuse the existing matching-set logic: the due predicate joins the status and search filters; the per-customer counts still cover the whole history).

- [ ] **Step 1: Write the failing tests** (`InquiryFollowUpDueTests`, rows inserted directly with `factory.WithDbAsync`, dates relative to Philippine today): the count is the number of inquiries with a date on or before today and not Closed (overdue, today, tomorrow excluded, no date excluded, Closed with a stray stored date excluded); the flat list with `followUp=due` returns only those, oldest date first; `followUp=DUE` works and `followUp=banana` returns the unfiltered list; due combines with `status` and `search`; the grouped endpoint with `followUp=due` returns only customers that have a due inquiry and only those inquiries in each, with the full-history counts intact; `follow-up-count` needs the inquiries permission (anonymous 401, Investor 403, Staff 200) and is not captured by an `{id}` route; the dashboard summary `followUpsDue` matches the count. Update the dashboard tests and any test that deserialises `DashboardSummary` so they still pass.
- [ ] **Step 2: Run them; expect red.**
- [ ] **Step 3: Implement**, then write the README and architecture docs.
- [ ] **Step 4: Run the filtered tests and the whole backend suite.**
- [ ] **Step 5: Commit** `feat(inquiries): due filter, due count and dashboard follow-ups card data`.

---

### Task 4: Follow-up control and notes on the inquiry row

**Files:**
- Modify: `frontend/src/features/inquiries/types.ts`, `frontend/src/features/inquiries/api.ts`, `frontend/src/features/inquiries/InquiryRow.tsx`, `frontend/src/features/inquiries/InquiriesPage.tsx` (only if the row needs a callback; prefer self-contained mutations inside the new components), `frontend/src/shared/styles/global.css`, `frontend/src/shared/test/fixtures.ts` (the inquiry fixture gains `followUpOn: null`, `notes: []`), `frontend/src/shared/lib/format.ts` if a date-only formatter is missing
- Create: `frontend/src/features/inquiries/FollowUpControl.tsx`, `frontend/src/features/inquiries/InquiryNotes.tsx`
- Test: `frontend/src/features/inquiries/FollowUpControl.test.tsx`, `frontend/src/features/inquiries/InquiryNotes.test.tsx`; extend `InquiriesPage.test.tsx` only where existing assertions need the new fields

**Interfaces:**
- Consumes: the API from Tasks 1 to 3 (inquiry JSON now has `followUpOn: string | null` and `notes: { id, text, createdAt, authorName }[]`).
- Produces:
  - `types.ts`: `InquiryNote { id: string; text: string; createdAt: string; authorName: string }`; `Inquiry` gains `followUpOn: string | null` (a `yyyy-MM-dd` date) and `notes: InquiryNote[]`.
  - `api.ts`: `adminInquiriesApi.addNote(id, text) : Promise<InquiryNote>` (`POST /admin/inquiries/{id}/notes`, body `{ text }`), `adminInquiriesApi.setFollowUp(id, followUpOn: string | null) : Promise<Inquiry>` (`PUT /admin/inquiries/{id}/follow-up`, body `{ followUpOn }`).
  - `FollowUpControl({ inquiry })` and `InquiryNotes({ inquiry })`, rendered by `InquiryRow` (below the message, above the action buttons), self-contained: each owns its form state and mutation, and on success **and** on error calls `queryClient.invalidateQueries({ queryKey: ['admin'] })` (the same refresh `InquiriesPage` uses, so counts and cards refresh too).
  - A helper `todayInManila(): string` (`yyyy-MM-dd` in the `Asia/Manila` zone, via `Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Manila' })`) used for the date input `min` and the overdue check; and `followUpStatus(followUpOn, today): 'overdue' | 'today' | 'later'`.

Behaviour (spec, Screens): the follow-up line reads "Follow up" plus a readable date (for example "Mon, Dec 21"), with a `badge badge--bad` "Overdue" when before today and a `badge` "Due today" when today; with no date and a non-Closed inquiry it reads "No follow-up set". A **Set follow-up** (no date) or **Change** (has a date) button reveals an inline form: a labelled date input (`min` = today in Manila), **Save** (`btn-primary`, disabled while empty or pending), **Clear** (only when a date is set), **Cancel**. A Closed inquiry shows no follow-up line and no controls. Server field errors (`followUpOn`) and 409 messages show in a `role="alert"` inside the form; a generic failure shows "Could not save the follow-up. Please try again." Notes: a button "Notes (n)" with `aria-expanded` toggles the panel; the panel lists notes newest first (author, `formatDateTime`, text; "No notes yet." when empty) and holds a labelled textarea (`maxLength` 1000), **Add note** (`btn-primary`, disabled when empty after trim or pending), and an alert for errors (`text` field error, or "Could not save the note. Please try again."). After a successful add the textarea clears and the panel stays open. Both controls need accessible names that include the customer name where the existing row buttons do (for example `aria-label={`Set follow-up for ${customerName}`}`) so they are unique in the grouped view.

- [ ] **Step 1: Write the failing tests** (Testing Library, `mockApi`, `signedIn('Staff')` where a role is needed): control shows "No follow-up set" and Set follow-up; picking a date and Save sends `PUT .../follow-up` with `{ followUpOn: 'yyyy-MM-dd' }` and refreshes; Change prefilled and Clear sends `null`; overdue and due-today badges (use a date derived from `todayInManila()` so the test is clock-independent); input `min` equals today in Manila; a 400 `followUpOn` error and a 409 message show; Closed shows no controls; notes toggle with count, newest first, empty state, add note sends `POST .../notes` with `{ text }`, clears and stays open, error alert, Add disabled for blank text; the row in both grouped and flat views renders both controls; every existing inquiries test still passes with the new fixture fields.
- [ ] **Step 2: Run them; expect red.** `npm --prefix frontend run test -- --run src/features/inquiries`.
- [ ] **Step 3: Implement** the types, api functions, helpers, the two components, row integration and the small CSS needed (reuse existing classes first).
- [ ] **Step 4: Run lint, typecheck, the inquiries tests, then the whole front-end suite and `npm run build`** (all from `frontend`).
- [ ] **Step 5: Commit** `feat(inquiries): follow-up date and notes on the inquiry row`.

---

### Task 5: Due filter chip, dashboard card, URL param, docs

**Files:**
- Modify: `frontend/src/features/inquiries/InquiriesPage.tsx`, `frontend/src/features/inquiries/api.ts`, `frontend/src/features/dashboard/DashboardPage.tsx`, `frontend/src/features/dashboard/types.ts`, `frontend/src/features/dashboard/DashboardPage.test.tsx`, `frontend/src/features/auth/auth.test.tsx` (its dashboard fixture), `frontend/src/shared/test/fixtures.ts` if it holds a dashboard fixture
- Test: extend `frontend/src/features/inquiries/InquiriesPage.test.tsx` and `DashboardPage.test.tsx`
- Docs: `README.md` (front-end behaviour, the chip, the card, the URL), `docs/architecture/frontend.md`, `docs/testing/phase1-manual-test-plan.md` (new cases FU1 onwards in a new subsection after the sales cases, plus a scenario row if the file has a scenario table: add S13)

**Interfaces:**
- Consumes: Task 3 API (`GET /admin/inquiries/follow-up-count`, `followUp=due` on both lists, `followUpsDue` on the dashboard summary) and Task 4 (components, `todayInManila`).
- Produces:
  - `api.ts`: `adminInquiriesApi.followUpCount() : Promise<{ due: number }>`; `InquiryFilters` gains `followUp?: 'due'`.
  - `InquiriesPage`: a fifth chip in the existing status group, label `Follow-up due (n)` (just `Follow-up due` while the count loads or fails), pressed state like the others. Choosing it clears the status filter (all statuses) and sends `followUp=due`; choosing any other chip leaves it. The count query key is under `['admin', ...]` so every existing invalidation refreshes it. The page reads `?followUp=due` from the URL once (`useSearchParams`) for its initial state, and nothing else is written to the URL. Query keys include the new filter so the lists refetch.
  - `DashboardSummary` (front end) gains `followUpsDue: number`; `DashboardPage` renders `<Stat label="Follow-ups due" ...>` right after "Open inquiries"; when the user `can('inquiries')` and the number is above 0 the card also shows a `Link` "View" to `/admin/inquiries?followUp=due` (a `hint`-style line inside the card; extend `Stat` minimally).

- [ ] **Step 1: Write the failing tests:** the chip shows the count and refreshes after a follow-up is set or cleared (mock the count endpoint twice); selecting the chip sends `followUp=due` without `status`, in both grouped and flat modes, and selecting "New" afterwards drops it; `?followUp=due` opens on the chip (render with `MemoryRouter initialEntries`); a failing count request leaves the chip usable with no number; the dashboard card shows the number, the View link appears only with the `inquiries` permission and a number above 0, and an investor sees the card without a link; the auth and dashboard fixtures include `followUpsDue`.
- [ ] **Step 2: Run them; expect red.**
- [ ] **Step 3: Implement** the page and dashboard changes, then the three docs. Manual cases FU1 to FU12 cover: add and read notes; set, change and clear a follow-up; past date refused in the browser; overdue and due-today badges; the due chip and its count; closing clears the date; recording a sale clears it; reopening does not restore it; the dashboard card and its View link; a Staff user doing all of it; an Investor seeing none of it.
- [ ] **Step 4: Run lint, typecheck, the whole front-end suite and `npm run build`; re-run the whole backend suite once** (the dashboard summary changed shape in Task 3, so a final pass proves both halves agree).
- [ ] **Step 5: Commit** `feat(inquiries): follow-up due filter, dashboard card and docs`.
