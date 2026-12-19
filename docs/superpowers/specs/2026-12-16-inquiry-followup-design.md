# Inquiry follow-up: design

Status: written by the assistant on the user's instruction ("do inquiry follow-up, prep the plan, then build") without a
separate design review. Every decision below is a judgment call that can be changed.

## Problem

An inquiry only has a status (New, Contacted, Closed). Staff cannot record what was said or quoted, and nothing tells them
which customers to call back, so leads go quiet. This adds two things to an inquiry, both inside the existing **Inquiries**
module and permission: a **notes** thread and a **follow-up date**, plus a "due" view so the day's calls are one click away.

## Decisions

1. **Notes are append-only.** A note is free text (1 to 1000 characters after trimming), with the time and the author's name
   copied at write time (like `Sale.SoldBy`). No edit, no delete. Allowed on an inquiry in any status (remarks after a sale
   are useful). Notes come back inside the inquiry, newest first (a handful per inquiry, so no separate read endpoint).
2. **Follow-up is one optional calendar date** on the inquiry (`FollowUpOn`, a `date`, Philippine calendar day, no time of
   day). "Call this customer back on Monday." Setting it again replaces it; clearing it sends `null`.
3. **Valid dates:** today (Philippine time) up to 365 days ahead. A past date is refused (400, field `followUpOn`).
4. **Closed inquiries have no follow-up.** Closing an inquiry (single, bulk, or by recording a sale) clears `FollowUpOn`.
   Setting a follow-up on a Closed inquiry is refused (409 "A closed inquiry has no follow-up."). Clearing is always allowed.
   Reopening does not bring the old date back. Marking Contacted does not touch it (a contacted customer may still need a call).
5. **Due** means `FollowUpOn <= today (Philippine time)` and status not Closed: due today or overdue.
6. **Permission:** everything uses the existing `inquiries` permission, so Staff and Owner can do it. No new permission.
7. **Concurrency:** setting a follow-up locks the inquiry row (`LockInquiryAsync`, inside a transaction) exactly like a status
   change, so a follow-up cannot be set on an inquiry that a parallel close or sale is closing.
8. **Out of scope** (YAGNI, can follow): editing or deleting notes, assigning an inquiry to a staff member, recurring follow-ups,
   email/SMS reminders, a per-user "my follow-ups" view.

## API (all under `/api/admin/inquiries`, permission `inquiries`)

| Method and path | Body | Result |
|---|---|---|
| `POST /{id}/notes` | `{ "text": string }` | 201 `{ id, text, createdAt, authorName }`. 404 unknown inquiry. 400 `text`: "Note text is required." (empty after trim), "Note must be 1000 characters or fewer." |
| `PUT /{id}/follow-up` | `{ "followUpOn": "yyyy-MM-dd" \| null }` | 200 the inquiry (same shape as the status update). 404 unknown. 400 `followUpOn`: "Pick today or a later date.", "Pick a date within a year.", "Date is invalid." (anything that is not a real `yyyy-MM-dd` date; `null` or a missing property clears). 409 for a Closed inquiry (setting only). |
| `GET /follow-up-count` | none | 200 `{ "due": int }` (count of due inquiries). |
| `GET /` and `GET /customers` | new optional query `followUp=due` | Only due inquiries, oldest follow-up date first (flat list: `FollowUpOn` then `CreatedAt`). In the grouped list only the due inquiries are shown inside each customer. Any other value of `followUp` is ignored. |

The inquiry JSON gains `followUpOn` (`"yyyy-MM-dd"` or `null`) and `notes` (array of `{ id, text, createdAt, authorName }`,
newest first). `GET /api/admin/dashboard/summary` gains `followUpsDue` (int, same definition as above).

## Data

- Table `InquiryNotes`: `Id`, `InquiryId` (FK to `Inquiries`, cascade delete), `Text` (max 1000), `CreatedAt`
  (`timestamptz`), `AuthorName` (max 200), index on (`InquiryId`, `CreatedAt`).
- Column `Inquiries.FollowUpOn` (`date`, null) with an index.
- One migration, `AddInquiryFollowUp`. No default rows.

## Screens

- **Inquiry row** (both the grouped and flat view): a "Follow-up" line. With a date it reads "Follow up Mon, Dec 21" and, when
  due or overdue, carries an "Overdue" or "Due today" badge. A **Set follow-up** / **Change** button opens a small inline form
  (date input, `min` today, Save, Clear when one is set, Cancel). Hidden for a Closed inquiry.
- **Notes** on the row: a "Notes (n)" toggle that expands the thread (author, time, text, newest first) and a textarea with an
  **Add note** button. Collapsed by default.
- **Inquiries page:** a fifth filter chip, **Follow-up due (n)**, in the same single-select group as All, New, Contacted and
  Closed (choosing it shows due inquiries of any status; choosing another chip leaves it). `n` comes from `follow-up-count`
  and refreshes after any change. The page reads `?followUp=due` once, to open on that chip.
- **Dashboard:** a "Follow-ups due" stat card next to "Open inquiries". A "View" link to `/admin/inquiries?followUp=due`
  shows only to a user who holds the `inquiries` permission.

## Testing

Backend (real database, as the Sales tests): note add and validation, 404; follow-up set, replace, clear, past and far-future
refusals, closed refusal; closing (single, bulk, sale) clears it; due filter and count (rows inserted directly with past dates,
since the API refuses them), dashboard count; permission and anonymous checks; migration/persistence. Frontend: row controls,
notes panel, due chip and count, dashboard card, URL param. Manual test cases are added to the test plan (FU1 onwards).
