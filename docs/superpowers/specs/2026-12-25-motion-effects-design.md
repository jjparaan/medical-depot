# Motion effects: design

Date: 2026-12-25. Status: approved.

## Goal

Four small effects that make the app feel smoother without slowing anyone down: pills that glide, loading placeholders that
fade into the content, panels and windows that open from their button, and toggles. Front end only: no API, database or
permission changes, and no new library.

## Decisions

| # | Decision |
|---|----------|
| 1 | Each effect is built once, in a shared component or hook, and every screen uses that one. |
| 2 | Windows and small panels animate when they open. They **close at once**. |
| 3 | If the opening of a window stutters or flickers on a slowed-down browser, windows get a plain fade instead. |
| 4 | On/off choices become toggles. Ticking several items from a list stays a checkbox (the Roles page). |
| 5 | Loading placeholders are for the first load only. Filtering, sorting and paging keep the present rows, as now. |

## Rules for all four

- 120 to 200 ms, ease-out. One set of CSS variables holds the times and the curve.
- Only `transform` and `opacity` move. The one exception is the text colour of pills and tabs, which changes with the glide.
- With `prefers-reduced-motion: reduce` nothing moves or fades: each thing is simply in its final state.
- Nothing waits for an animation. Clicks, focus, requests and announcements happen at the moment they do now.
- Without JavaScript measurements, or in a browser that lacks a feature, the final state is still right. The resting look
  never depends on a measured position, so resizing, wrapping or a late font cannot leave a highlight in the wrong place.

## 1. Pill and tab glide

The highlight moves from the old choice to the new one in 180 ms.

**Where**

| Group | Screens |
|-------|---------|
| Categories | Shop |
| Status, with the follow-ups due as one of the choices | Inquiries |
| Status | Purchasing orders |
| Period | Sales list, sales summary |
| Period (day ranges and All time) | Reports |
| Paid by | New sale, Mark as sold, Change payment |
| Underline of the tabs | Reports, Purchasing |

- The report period buttons keep their present look; only their highlight glides.
- The highlight passes behind the words of the pills in between, never over them.
- **On another line:** when the old and new pill are not on the same line, the new highlight fades in where it is.
- **No old choice** (Paid by before the first pick): it fades in.
- **A quick second click** starts from where the highlight is at that moment, or from the previous choice. It never queues.
- **First show:** nothing moves when a page opens. The Purchasing tabs are two pages, so their underline glides only right
  after a click on the other tab.
- Pressed state, radio behaviour, focus rings and high-contrast colours stay as they are.

## 2. Loading placeholders

Grey shapes in place of the "Loading…" lines, then a 150 ms fade into the content.

| Shape | Used for |
|-------|----------|
| Table rows | Suppliers, sales, users, settings, audit log, reports, earlier cash counts |
| Product cards | Shop |
| Cards | Products, purchasing orders (two columns), inquiries (one column) |
| Figures | Dashboard, sales summary |
| Form or details | Product form and page, order form and page, sale page, cash count, Mark as sold, roles |

- On a phone the table shape becomes cards, as the tables do.
- **Shown after 200 ms.** Before that the space is empty. When the data comes sooner, the shapes were never seen and the
  content appears without a fade.
- The shapes roughly match the size of what comes. An exact match is not promised: the number of rows is not known yet.
- Titles, tabs, filters and buttons that are already on screen during loading stay. A page that shows only a line of text
  while loading (Dashboard, Reports) also shows its title.
- **Screen readers:** the present words ("Loading products…") stay as a status message; the shapes are hidden from them.
- **Errors and empty lists** replace the shapes at once, with today's words and Retry buttons.
- The shapes do not pulse or shimmer.
- **The sign-in check** when an admin page is refreshed (added after the user's test): the top bar and the empty sidebar are
  there at once. After 200 ms grey lines take the place of the menu and the page's title.
- **Not changed:** buttons that say "Uploading…".

## 3. Opening from the button

**Small panels** grow from 96% to full size while fading in, 140 ms:

| Panel | Grows from |
|-------|-----------|
| Date calendar | The corner at its button: top left, or top right where the calendar is aligned right |
| Notification panel | Top right. On a phone, where it is as wide as the screen: from the top |
| Dropdown lists | The top. Only in browsers that let us style the list; elsewhere it stays the browser's own |

A dropdown that opens upwards for lack of room still grows from its top edge. That is accepted.

**Windows** (every use of the shared `Modal`):

- The dark background and the window fade in together. The window starts at 96% and shifted at most 24 px towards the button
  that opened it, and settles in its normal place in 180 ms.
- The button is the one that focus returns to on closing. If there is none, or it is not on screen, the window only fades.
- On a phone (below 720 px) it only fades.
- **No flicker:** the button and the window are measured once, before the browser first draws the window. It is never drawn
  in its final place first, and nothing is measured while it moves. Shadows, blur and size are not animated.
- Focus goes into the window at once, Escape works during the animation, and the page behind is locked as now.
- A window whose content is still loading (Mark as sold) does not animate again when the content arrives.

**Closing** is immediate for all of them. A closing animation would mean keeping 14 windows alive after they are done, with
a risk of flicker and of a second click landing on them.

## 4. Toggles

- **Become toggles:** Prescription only, Tracks expiry, Senior/PWD discount and Published (product form); Active (supplier);
  Active (user); Low stock only (products); Group by customer (inquiries); Show empty batches (product batches).
- **Stay checkboxes:** the modules on the Roles page.
- 44 by 24 px, in the place the checkbox had, with the label beside it. The row stays at least 44 px high.
- **Squash:** while pressed the knob gets a little wider; on release it slides across in 160 ms.
- On and off differ by the knob's position as well as by colour, also in high-contrast mode. Disabled ones are dimmed and do
  not squash.
- It is still a real checkbox underneath, announced as a switch ("on" or "off"). Space and a click on the label work.
- Filters take effect at once. In a form a toggle takes effect on **Save**, as the checkbox did.
- The user form's hint changes from "Unticking it signs the person out…" to "Turning it off signs the person out…".

## Testing

**Automated**

- Toggles: role, name, state, keyboard, disabled; each screen still sends the same values.
- Glide: which pill is pressed, no animation on first show, on another line or with reduced motion, and a safe result where
  the browser cannot animate.
- Loading: the status words, nothing visible before 200 ms, a fade only when the shapes were seen, errors and empty lists.
- Windows: focus, Escape, Tab, returned focus and scroll lock as before; the starting shift is limited and points at the
  button; no button, a phone or reduced motion means no movement.
- All present tests keep passing. Tests that look for the nine toggles as checkboxes change to switches, nothing else.

**In the browser**, at 375, 1024 and 1366 px

- With the processor slowed 4 times: open Mark as sold, Change payment and Edit user. No frame shows the window in its final
  place before it moves, and the movement itself causes no frame longer than 50 ms. Otherwise decision 3 applies.
- A slowed connection for the placeholders, and a fast one to see that nothing flashes.
- Reduced motion switched on.
- Printed slip and printed report: unchanged.

## Documentation

`docs/architecture/frontend.md` (the shared pieces and the rules), the manual test plan (new cases, "tick" becomes "turn on"
for the nine toggles), and the personal `/project-stack` notes, which still say that Medical Depot does not have these
effects and that windows animate when they close.

## Order of work

1. Toggles. 2. Pill and tab glide. 3. Loading placeholders. 4. Panels and windows. 5. Documentation.

## Not included

- Closing animations, page transitions, moving list rows, and animated charts or numbers.
- Changes to the menu drawer, the menu arrows and the pop-up messages, which already have their own motion.
- A setting to switch the effects off: the device's own setting is followed.
