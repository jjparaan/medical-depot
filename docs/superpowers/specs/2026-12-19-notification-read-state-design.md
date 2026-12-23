# Notification read state: design

Status: design approved in chat on 2026-12-19, and the user asked for it to be built straight away. Three questions were put to the
user and answered: (1) a notification is **one per item** (each expired lot, each low-stock product, each due follow-up), not four
summary rows; (2) a read notification that is removed after its retention time **stays gone** while the same problem lasts;
(3) a notification **disappears at once** when its problem is fixed, read or not. Everything else below (the 48-hour default and
the 1 to 720 range, ordering, the 50-item cap, the item texts) is the assistant's judgment and can be changed.

## Problem

The admin bell shows four live counts ("4 products low on stock"). They have no identity, so nothing can be marked read, nothing can
age out, and nothing can say which product or lot needs attention. The user wants the bell to work like Facebook's: unread
notifications are shaded, there is a **Mark all as read** action, a read notification lingers for a while (48 hours by default,
a System Setting) and then goes away, and an empty bell says "No new notifications" with a slashed-eye icon.

## Decisions

1. **Notifications stay derived, read state is stored.** There is no notifications table and no background job. The list is still
   computed live from stock, batches and inquiries. The only new data is a per-person record of what was read and when.
2. **Four kinds, one notification per item.** The key of a notification is `(kind, subjectId)`:

   | Kind | Subject | Present while | Needs permission |
   |---|---|---|---|
   | `batch-expired` | the batch id | the batch has stock and its expiry date is before today | `products` |
   | `batch-soon` | the batch id | the batch has stock and expires from today to today + `expiry_alert_days` | `products` |
   | `low-stock` | the product id | stock on hand is at or below the reorder level | `products` |
   | `follow-up` | the inquiry id | the inquiry is due (`DueOn`: follow-up date on or before today, not Closed) | `inquiries` |

   These are the same definitions the dashboard, the Products filter and the old bell used (`ExpiryRules.FlaggedAsync`,
   `Inquiries.DueOn`, the low-stock sum). A batch that passes its expiry date stops being `batch-soon` and becomes `batch-expired`,
   which is a different key, so it is a new, unread notification.
3. **Read state is per person.** A record `(UserId, Kind, SubjectId, ReadAt)` exists once a user has read a notification. Each
   user's bell is independent, which matters because users see different kinds.
4. **Visibility of one notification for one user:**
   - no record: shown, **unread**;
   - a record read less than `notification_read_retention_hours` ago: shown, **read**;
   - a record read that long ago or longer: hidden, and it **stays hidden** while the problem lasts (the record is kept as the marker).
   "Less than N hours ago" means `ReadAt > now - N hours`. The setting is applied when the list is built, so changing it
   affects notifications that were already read.
5. **A fixed problem disappears now, and a recurrence is new, for everyone.** When the list is built, the records of **all
   users** of a kind the caller may see (the kinds whose live set was computed) whose `(kind, subject)` is no longer in the live
   set are deleted. The live set is global, not per person, so this is safe, and it means the cleanup does not depend on each
   user polling: a problem that is fixed and recurs while someone is signed out or in a background tab still shows to them as
   new, because whoever with the permission loaded the bell in between cleared their old record. A fixed problem vanishes (it is
   no longer in the live set), and if it happens again it has no record and shows as unread. Kinds the caller did not compute
   are never touched. This is best-effort housekeeping inside the list request: a concurrent request deleting the same rows is
   ignored (the save rolls back as a whole and the next request retries).
6. **Marking read.** Two calls, both for the signed-in user only and both idempotent:
   - read these items: ignores any item that is not currently in that user's live, permitted set, and never moves the `ReadAt`
     of an item already read (so reading again does not extend its retention);
   - read all: marks every currently shown unread item.
   Both tolerate a racing duplicate insert (unique key) by treating it as already read. Neither is audited: it is personal screen
   state, not a business change.
7. **System Setting** `notification_read_retention_hours`, Integer, default `48`, range 1 to 720 (30 days), description "How many
   hours a notification you have read stays in the bell before it is removed." This makes 11 built-in settings. Saving
   settings refreshes the bell right away (this also closes a known gap where the bell could be stale for up to 60 seconds).
8. **List shape and order.** Unread first, then read; within each, by kind (expired, expiring soon, low stock, follow-up), then
   expired and expiring soon by expiry date (soonest first), low stock by units on hand (fewest first) then name, follow-ups by
   follow-up date (oldest first). At most 50 items are returned; `UnreadCount` and `TotalCount` count everything, so the badge is
   always the true unread total and the panel can say "Showing the first 50 of N".
9. **Texts and links** (composed in the front end from structured fields; the server sends numbers, not sentences):
   - `batch-expired`: "{Product}: lot {Lot} expired {n} day(s) ago", links to the product page `/admin/products/{productId}`;
   - `batch-soon`: "{Product}: lot {Lot} expires in {n} day(s)" ("today" when 0), links to the product page;
   - `low-stock`: "{Product}: {q} left (reorder at {r})", or "{Product}: out of stock" at 0, links to the product page;
   - `follow-up`: "Call back {Customer}" with "due today" or "{n} day(s) overdue", links to `/admin/inquiries?followUp=due`
     (there is no single-inquiry page).
10. **Bell UI.**
    - The badge counts **unread** only (hidden at 0; "99+" above 99). The button's label is "Notifications, N unread" or
      "Notifications".
    - Panel header: the title "Notifications" and a **Mark all as read** text button, disabled when nothing is unread.
    - **Unread rows are shaded** (a brand-tinted background, bolder text and a small dot); read rows are plain.
    - Clicking a row marks that notification read (the list updates at once, before the server answers) and follows its link.
    - No notifications at all: a slashed-eye icon and "No new notifications".
    - The list scrolls inside the panel (the panel never grows past the screen). The phone sheet keeps its current width rules.
    - The bell still hides for a user who may open neither Products nor Inquiries, and still refreshes every 60 seconds and on
      window focus.
11. **The endpoint changes shape.** `GET /api/notifications` now returns `{ items, unreadCount, totalCount }` instead of the four
    counts; the bell is its only user. The route stays outside `/api/admin` (sign-in only, filtered by permission in the handler).
    The two new calls are `POST /api/notifications/read` (`{ items: [{ kind, subjectId }] }`, 1 to 100 items) and
    `POST /api/notifications/read-all`, both returning 204.

## Data

- Table `NotificationReads`: `UserId` text, `Kind` text (up to 20), `SubjectId` uuid, `ReadAt` timestamptz; primary key
  `(UserId, Kind, SubjectId)`. No foreign key to users (identity ids are strings and users are deactivated, not deleted); a stale
  record is harmless and is removed by the housekeeping in decision 5 (for all users, by whoever loads the bell) when its
  problem clears.
- EF migration `AddNotificationReads`. Setting seeded on startup like the others.

## API

```
GET  /api/notifications            -> { items: [NotificationItem], unreadCount, totalCount }
POST /api/notifications/read       { items: [{ kind, subjectId }] }  -> 204
POST /api/notifications/read-all                                      -> 204

NotificationItem {
  kind: "batch-expired" | "batch-soon" | "low-stock" | "follow-up",
  subjectId: guid,
  read: bool,
  productId: guid | null, productName: string | null,   // batch and low-stock kinds
  lotNumber: string | null,                              // batch kinds
  days: int | null,        // batch-expired: days since expiry; batch-soon: days left; follow-up: days overdue (0 = due today)
  quantity: int | null,    // batch kinds: units in the lot; low-stock: units on hand
  reorderLevel: int | null,                              // low-stock
  customerName: string | null                            // follow-up
}
```

Errors: an unknown `kind` in the read call or an empty or oversized list is a 400 (the usual validation shape).

## Testing

- API tests (real Postgres, one database per class), one class `NotificationReadTests`: new items are unread; reading one marks only
  it and is per person (a second user still sees it unread); a read item stays in the list inside the retention window and is
  hidden after it (use a changed `notification_read_retention_hours` of 1 and a clock or a stored `ReadAt` set in the past) and
  stays hidden; a fixed problem disappears (read and unread) and its record is deleted, also when a different user loads the bell, and the recurrence is unread; records of kinds the
  caller may not see are never cleared; mark all
  marks only what the user may see; items outside the user's permissions or not currently live are ignored; reading twice keeps
  the first `ReadAt`; the setting's range and default; ordering and the 50-item cap with true counts; a batch moving from soon to
  expired is a new unread item. `NotificationsTests` is rewritten for the new shape.
- Existing tests that count settings (10 to 11) and the RBAC and audit route guards are updated for the new settings and routes.
- Front-end tests: unread rows are shaded and read rows are not; the badge is the unread count; clicking a row marks it read
  and keeps the link; Mark all as read is disabled at 0 unread and calls the API otherwise; the empty state shows the icon and
  "No new notifications"; the "first 50" note; the settings save refreshes the bell.
- Manual test plan gets a new section with the cases below the existing notification ones.

## Out of scope

- Notification times ("2 hours ago"): derived notifications have no creation time, so they are ordered by severity, not recency.
- Per-notification "mark as unread" and a dismiss button: not asked for.
- Email, push or sound alerts.
- A notification page or history beyond the bell.

## Addendum: new inquiries (2026-12-23)

Approved after the first release. A fifth kind, `new-inquiry` (subject: the inquiry; permission `inquiries`), is live while the
inquiry's status is New. Text "New inquiry from {Customer}", links to `/admin/inquiries?status=New` (there is no single-inquiry
page). It comes first in the kind order, newest first. Read state and retention work as for the other kinds.
