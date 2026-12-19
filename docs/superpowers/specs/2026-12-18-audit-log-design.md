# Audit log: design

Status: agreed with the user in conversation on 2026-12-18 (scope, access, detail, retention, screen and capture approach
were each chosen by the user; the rest follows from them). Written for review before a plan is made.

## Problem

Parts of the app already remember who did what: a stock movement keeps `CreatedBy`, a sale keeps `SoldBy` and `VoidedBy`, a note
keeps `AuthorName`. Nothing else does, and there is no single place to look. Nobody can answer "who changed this price?", "who
gave Staff access to Reports?" or "who reset this password and when?". This adds one **audit log**: an append-only record of
who did what and when, with before and after values for changes, and one **Audit log** page for the Owner and SuperAdmin to read it.

## Decisions

1. **What is recorded** (all of these, chosen by the user):
   - **Sales:** `sale.recorded`, `sale.voided` (with the void reason).
   - **Stock:** `stock.moved` (every stock movement: product, signed quantity, reason).
   - **Products:** `product.created`, `product.updated` (before/after of each changed field), `category.created`.
   - **Users:** `user.created`, `user.updated` (name, role, active), `user.password_reset`, `user.unlocked`.
   - **Roles:** `role.created`, `role.deleted`, `role.access_changed` (the permissions granted or removed, per role).
   - **Settings:** `setting.created`, `setting.updated` (before/after).
   - **Inquiries:** `inquiry.status_changed` (single: one entry; bulk: one entry listing the customers and the new status),
     `inquiry.followup_set`, `inquiry.followup_cleared`, `inquiry.note_added` (the note text is not copied; it lives on the
     inquiry).
   - **Sign-ins:** `auth.login`, `auth.login_failed`, `auth.locked_out`.
   - **Not recorded:** reads, and a customer submitting an inquiry from the shop (there is no signed-in actor).
2. **Entries are append-only and kept forever.** No endpoint or code path edits or deletes an entry; there is no purge.
3. **Each entry holds:** `At` (UTC), the actor's id and name (copied at write time like `InquiryNote.AuthorName`; the actor is
   null for a failed sign-in), `Area`, `Action` (the codes above), a one-sentence `Summary`, the target (`TargetType`,
   `TargetId`, `TargetLabel` such as the product name), `Changes` (a list of `{ field, before, after }`, each value text of at
   most 500 characters) and, for sign-in entries only, the attempted username (at most 100 characters) and the IP address.
4. **Never stored:** passwords, password hashes, tokens, security stamps. Password reset and sign-in entries carry no secret.
5. **Capture is explicit, per action** (approach A, chosen by the user). A small `IAuditLog` in Application is called by each
   write use case. For actions that save through the database context (sales, stock, products, categories, settings,
   inquiries, role access) the entry is added to the same context and saved by the use case's own `SaveChanges`, so the change
   and its entry are committed together or not at all. Account actions (create, edit, reset, unlock, role create/delete) save
   through ASP.NET Identity's own save, so their entry is written immediately after the Identity call succeeds (a separate
   save); a failure there is logged and does not undo the change. Sign-in entries are written by `Login`.
6. **A guard test** lists every non-GET route in the API and fails unless the route records an entry or is on a short, justified
   exemption list (the public inquiry submit, and anything else that has no signed-in actor). A future write action that forgets
   to record an entry therefore breaks the build.
7. **Permission:** a new `audit` permission ("Audit log"). A migration gives it to Owner and SuperAdmin. SuperAdmin can grant
   it to other roles on the Roles page like any other module (SuperAdmin's own grant stays locked on). The API and page need
   it; nothing else changes who can do what.
8. **Failed sign-in volume:** the existing login rate limit already bounds attempts, so failed-login entries cannot grow without
   bound from one source. The attempted username is trimmed and capped at 100 characters.
9. **No backfill.** The log starts when the feature ships. Existing stock movements, sales and notes keep their own records.

## API (all under `/api/admin/audit`, permission `audit`, read-only)

| Route | Result |
|---|---|
| `GET /` | `{ items, total, page, pageSize }`, newest first (`At` desc, then `Id` desc). Query: `from`, `to` (`yyyy-MM-dd`, Philippine days, inclusive), `actorId`, `area`, `search` (summary, target label or actor name, case-insensitive), `page`, `pageSize` (default 25, max 100). |
| `GET /filters` | `{ actors: [{ id, name }], areas: [...] }`: the people who appear in the log and the fixed list of areas. |

An entry is `{ id, at, actorId, actorName, area, action, summary, targetType, targetId, targetLabel, changes: [{ field, before, after }] }`.
Unknown `area` values and an unparseable date return 400 with the field name. There is no POST, PUT or DELETE on this group.

## Data

New table `AuditEntries` (one migration `AddAuditLog`, which also adds the `audit` permission for Owner and SuperAdmin):
`Id` (guid), `At` (timestamptz), `ActorId` (text, null), `ActorName` (varchar 200, null), `Area` (varchar 30), `Action`
(varchar 60), `Summary` (varchar 500), `TargetType` (varchar 40, null), `TargetId` (varchar 64, null), `TargetLabel`
(varchar 200, null), `Changes` (jsonb, default empty list), `Username` (varchar 100, null), `IpAddress` (varchar 64, null).
Indexes: `At` desc; (`Area`, `At` desc); (`ActorId`, `At` desc). `IAppDbContext` gains `AuditEntries`. Nothing seeded.

## Screens

- A new **Audit log** entry in the admin sidebar, shown with the `audit` permission, route `/admin/audit`.
- Filters: date range (from and to, using the shared calendar), person, area, and a search box. Newest first, paged.
- Each row: time (Philippine local, like the rest of the app), person, an area badge and the summary. Tapping a row opens its
  before/after table (field, before, after) when the entry has changes. Sign-in rows show the attempted username and IP.
- Empty state: "No entries match." Error state follows the other admin pages. On a phone each entry stacks as a card.
- The page has no buttons that change anything.

## Testing

- Per recorded action: the entry exists with the right area, action, actor, target and before/after values; passwords and tokens
  appear nowhere in any entry.
- Atomicity: when the change fails (validation, conflict) no entry is left behind; a rolled-back change leaves none.
- The guard test from decision 6; the RBAC route table gains the two audit routes (anonymous 401, Staff and Investor 403 by
  default, Owner and SuperAdmin 200, granted custom role 200).
- Filters (date range in Philippine days, person, area, search), ordering, paging, 400s for bad input.
- Front end: the page (list, filters, expand, empty, error, phone layout classes), the sidebar entry only with the permission.
- Manual test plan cases AU1 onward and a scenario row; README and architecture docs (backend and frontend) updated.

## Out of scope

Per-record "History" tabs on products or inquiries, exporting the log, purging or archiving, alerting on events, recording
reads or page views, recording customers' public inquiry submissions, and any edit of the log.
