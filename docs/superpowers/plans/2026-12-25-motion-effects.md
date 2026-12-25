# Motion Effects Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pills and tabs whose highlight glides, loading placeholders, panels and windows that open from their button, and toggles instead of on/off checkboxes.

**Architecture:** Each effect lives once in `frontend/src/shared` and every screen uses that one. All movement is a CSS animation or transition in one "motion" section of `global.css`; React only sets an attribute and, where a position is needed, two CSS variables, in a layout effect before the first paint. The resting look never needs JavaScript.

**Tech Stack:** React 19, TypeScript, plain CSS, Vitest + Testing Library. No new package.

**Spec:** `docs/superpowers/specs/2026-12-25-motion-effects-design.md`

## Global Constraints

- Front end only. No API, database, permission or package change.
- 120 to 200 ms, ease-out. The times and the curve are CSS variables on `:root`; no other place holds a duration.
- Only `transform` and `opacity` are animated. The one exception: the text colour of pills and tabs changes with the glide.
- `prefers-reduced-motion: reduce`: nothing moves or fades. This is done in CSS, not in JavaScript.
- Nothing waits for an animation: clicks, focus, requests and announcements happen when they do now.
- Panels and windows **close at once**. No closing animation.
- The resting look never depends on a measured position.
- `frontend/src/shared` imports nothing from `frontend/src/features`.
- Interface words: "Prescription only", "Tracks expiry (lot numbers and expiry dates)", "Senior/PWD discount", "Published (visible in the shop)", "Active", "Low stock only", "Group by customer", "Show empty batches" stay exactly as they are. Every "Loading …" text stays exactly as it is.
- The printed slip and the printed report do not change.
- Existing tests keep passing. A test is changed only where this plan names the reason, never by weakening what it checks.
- Comments and doc comments in short, plain English, in the style of the file around them.

## File structure

| File (under `frontend/src/`) | Responsibility |
|---|---|
| `shared/components/Field.tsx` | `CheckField` becomes `ToggleField` |
| `shared/lib/useGlide.ts` (new) | Finds the old and new choice and marks the new one to glide or fade in |
| `shared/lib/useSlow.ts` (new) | `useSlow`, `useReveal`: whether loading took long enough to show shapes |
| `shared/components/Loading.tsx` (new) | The status words and the grey shapes |
| `shared/lib/openFrom.ts` (new) | How far a window starts towards its button |
| `shared/components/Modal.tsx` | Uses `openFrom` before the first paint |
| `shared/styles/global.css` | One "motion" section, placed just before the "daily sales report, printed" section |

---

### Task 1: Toggles

**Files:**
- Modify: `frontend/src/shared/components/Field.tsx`, `frontend/src/features/users/EditUserModal.tsx`, `frontend/src/shared/styles/global.css`
- Modify (rename only): `InquiriesPage.tsx`, `BatchesTable.tsx`, `ProductFormPage.tsx`, `ProductsPage.tsx`, `SupplierModal.tsx`
- Test: `frontend/src/shared/components/ToggleField.test.tsx` (new), and the tests that look for these nine as checkboxes

**Interfaces:**
- Produces: `ToggleField({ id, label, checked, onChange, disabled?, hint?, error? })` from `@/shared/components/Field`, `onChange: (checked: boolean) => void`. `CheckField` no longer exists. CSS variables `--motion-ease`, `--motion-toggle`, `--motion-glide`, `--motion-reveal`, `--motion-panel`, `--motion-window` and the "motion" section for the later tasks.

- [ ] **Step 1: Write the failing test** `ToggleField.test.tsx`

```tsx
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { ToggleField } from './Field'

function Example({ onChange, ...rest }: { onChange?: (checked: boolean) => void; disabled?: boolean; hint?: string; error?: string }) {
  const [on, setOn] = useState(false)
  return (
    <ToggleField
      id="low"
      label="Low stock only"
      checked={on}
      onChange={(checked) => {
        setOn(checked)
        onChange?.(checked)
      }}
      {...rest}
    />
  )
}

describe('ToggleField', () => {
  it('is a switch with its label as the name, turned by a click on either and by Space', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<Example onChange={onChange} />)
    const toggle = screen.getByRole('switch', { name: 'Low stock only' })
    expect(toggle).not.toBeChecked()

    await user.click(toggle)
    expect(toggle).toBeChecked()
    await user.click(screen.getByText('Low stock only'))
    expect(toggle).not.toBeChecked()
    toggle.focus()
    await user.keyboard(' ')
    expect(toggle).toBeChecked()
    expect(onChange.mock.calls).toEqual([[true], [false], [true]])
  })

  it('does nothing while disabled', async () => {
    const onChange = vi.fn()
    render(<Example onChange={onChange} disabled />)
    await userEvent.click(screen.getByText('Low stock only'))
    expect(screen.getByRole('switch')).toBeDisabled()
    expect(onChange).not.toHaveBeenCalled()
  })

  it('is described by its hint and then its error, and has no description without them', () => {
    const { rerender } = render(<Example hint="Shown in the shop." error="Not allowed." />)
    expect(screen.getByRole('switch')).toHaveAccessibleDescription('Shown in the shop. Not allowed.')
    expect(screen.getByRole('switch')).toHaveAttribute('aria-invalid', 'true')
    rerender(<Example />)
    expect(screen.getByRole('switch')).not.toHaveAttribute('aria-describedby')
    expect(screen.getByRole('switch')).not.toHaveAttribute('aria-invalid')
  })
})
```

- [ ] **Step 2: Run it.** `npx vitest run src/shared/components/ToggleField.test.tsx`. Expected: FAIL, `ToggleField` is not exported.

- [ ] **Step 3: Replace `CheckField` in `Field.tsx`**

```tsx
interface ToggleFieldProps {
  id: string
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
  disabled?: boolean
  hint?: string
  error?: string
}

/**
 * One thing that is on or off, with its label beside it. It is a real checkbox underneath, so forms, the keyboard and
 * screen readers work as usual. For ticking several items from a list use plain checkboxes instead.
 */
export function ToggleField({ id, label, checked, onChange, disabled, hint, error }: ToggleFieldProps) {
  const describedBy = [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ')
  return (
    <div className="field">
      <div className="toggle-row">
        <input
          id={id}
          type="checkbox"
          role="switch"
          className="toggle"
          checked={checked}
          disabled={disabled}
          aria-describedby={describedBy || undefined}
          aria-invalid={error ? true : undefined}
          onChange={(event) => onChange(event.target.checked)}
        />
        <label htmlFor={id}>{label}</label>
      </div>
      {hint && (
        <span id={`${id}-hint`} className="field-hint">
          {hint}
        </span>
      )}
      {error && (
        <span id={`${id}-error`} className="field-error">
          {error}
        </span>
      )}
    </div>
  )
}
```

If the linter asks for `aria-checked`, add `aria-checked={checked}`.

- [ ] **Step 4: Use it.** Rename at the five `CheckField` users. In `ProductFormPage` the separate `isPrescriptionOnly` error line moves into the `error` prop. In `EditUserModal` replace the whole "Active" block (`<div className="field"><div className="check-row">…`) with:

```tsx
<ToggleField
  id="editUserActive"
  label="Active"
  checked={isActive}
  onChange={setIsActive}
  hint="Account can sign in. Turning it off signs the person out and they cannot sign in again until the account is reactivated."
  error={firstError(errors, 'isActive')}
/>
```

`RoleDetail.tsx` keeps its checkboxes and is not touched.

- [ ] **Step 5: CSS.** On `:root`, after `--radius`:

```css
  /* Motion: every time and the one curve are here (see "motion" below). */
  --motion-ease: cubic-bezier(0.2, 0, 0, 1);
  --motion-toggle: 160ms;
  --motion-glide: 180ms;
  --motion-reveal: 150ms;
  --motion-panel: 140ms;
  --motion-window: 180ms;
```

Rename `.field--check, .check-row` to `.toggle-row` (delete both old names if nothing else uses them; check with grep). After the checkbox rules:

```css
/* On or off: a checkbox drawn as a track with a knob. The place of the knob tells the state, not only the colour. */
input[type='checkbox'].toggle, .field input[type='checkbox'].toggle {
  position: relative;
  width: 2.75rem;
  height: 1.5rem;
  border-color: var(--color-muted);
  border-radius: 999px;
  background: #fff;
}
.toggle::before {
  content: '';
  position: absolute;
  top: 2px;
  left: 2px;
  width: 1rem;
  height: 1rem;
  border-radius: 999px;
  background: var(--color-muted);
  transform-origin: left center;
}
input[type='checkbox'].toggle:checked, .field input[type='checkbox'].toggle:checked { border-color: var(--color-primary); background: var(--color-primary); }
.toggle:checked::before { background: #fff; transform: translateX(1.25rem); transform-origin: right center; }
/* The squash: the knob is pressed wider, away from the edge it rests on. */
.toggle:active:not(:disabled)::before { transform: scaleX(1.25); }
.toggle:checked:active:not(:disabled)::before { transform: translateX(1.25rem) scaleX(1.25); }
@media (forced-colors: active) {
  .toggle::before { background: CanvasText; }
  input[type='checkbox'].toggle:checked, .field input[type='checkbox'].toggle:checked { border-color: Highlight; background: Highlight; }
  .toggle:checked::before { background: HighlightText; }
}
```

The track is 44 by 24 px with its 2 px border, so the knob (16 px, 2 px from the inside of the border) travels exactly 20 px. A new section just before "daily sales report, printed":

```css
/* ---- motion. Only transform and opacity move (and the text colour of pills and tabs); times are on :root. ---- */
.toggle::before { transition: transform var(--motion-toggle) var(--motion-ease); }

/* Someone who asked their device for less motion gets every final state at once. Keep this last in the section. */
@media (prefers-reduced-motion: reduce) {
  .toggle::before { transition: none; }
}
```

- [ ] **Step 6: Existing tests.** Change `getByRole('checkbox', …)` to `getByRole('switch', …)` only for the nine toggles, and the user form's hint words where a test quotes them. `RolesPage` tests stay on `checkbox`.
- [ ] **Step 7:** run the new test and the tests of `inquiries`, `products`, `purchasing`, `users`, `roles`; `npx tsc -b`; `npx eslint .`. All pass.
- [ ] **Step 8: Commit** `feat(admin): toggles for on/off choices`

---

### Task 2: Pill and tab glide

**Files:**
- Create: `frontend/src/shared/lib/useGlide.ts`, `frontend/src/shared/lib/useGlide.test.tsx`
- Modify: `CatalogPage.tsx`, `InquiriesPage.tsx`, `OrdersPage.tsx`, `PeriodChips.tsx`, `PaymentFields.tsx`, `RangeSelector.tsx`, `ReportsPage.tsx`, `PurchasingTabs.tsx`, `global.css`
- Test: `frontend/src/features/purchasing/PurchasingTabs.test.tsx` (new)

**Interfaces:**
- Consumes: `--motion-glide`, `--motion-ease` and the "motion" section from Task 1.
- Produces: `useGlide<T extends HTMLElement>(value: string | number | null, startFrom?: () => string | null): RefObject<T | null>`. The container gets the returned ref and the class `glide`.

**How it works.** The highlight is the `::after` of the chosen pill, at rest in its own place by CSS alone. When `value` changes, the hook measures the old and the new pill once, before paint, and sets on the new one `data-glide="move"` with `--glide-x` and `--glide-scale` (start where the old one is) or `data-glide="fade"`. A CSS animation does the rest. The pill's surface is a `::before` below the highlight, so the highlight passes over the surfaces and under the words.

- [ ] **Step 1: Write the failing tests** `useGlide.test.tsx`

```tsx
import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { useGlide } from './useGlide'

type Place = { left: number; top?: number; width: number }

function Pills({ value, places, startFrom }: { value: string | null; places: Record<string, Place>; startFrom?: () => string | null }) {
  const group = useGlide<HTMLDivElement>(value, startFrom)
  return (
    <div ref={group} className="glide">
      {Object.entries(places).map(([name, { left, top = 0, width }]) => (
        <a
          key={name}
          href={`/${name}`}
          aria-current={name === value ? 'page' : undefined}
          ref={(item) => {
            if (item) item.getBoundingClientRect = () => new DOMRect(left, top, width, 44)
          }}
        >
          {name}
        </a>
      ))}
    </div>
  )
}

const row = { one: { left: 0, width: 50 }, two: { left: 60, width: 100 }, below: { left: 0, top: 52, width: 80 } }
const pill = (name: string) => screen.getByText(name)

describe('useGlide', () => {
  it('leaves the first choice where it is', () => {
    render(<Pills value="one" places={row} />)
    expect(pill('one')).not.toHaveAttribute('data-glide')
  })

  it('starts the new highlight at the old choice, at its place and width, and clears the old one', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="two" places={row} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'move')
    expect(pill('two').style.getPropertyValue('--glide-x')).toBe('-60px')
    expect(pill('two').style.getPropertyValue('--glide-scale')).toBe('0.5')

    rerender(<Pills value="one" places={row} />)
    expect(pill('one')).toHaveAttribute('data-glide', 'move')
    expect(pill('one').style.getPropertyValue('--glide-x')).toBe('60px')
    expect(pill('two')).not.toHaveAttribute('data-glide')
  })

  it('fades in on another line, and when nothing was chosen before', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="below" places={row} />)
    expect(pill('below')).toHaveAttribute('data-glide', 'fade')

    rerender(<Pills value={null} places={row} />)
    rerender(<Pills value="two" places={row} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'fade')
  })

  it('does nothing when the choice stays, or only appears later (its pills were still loading)', () => {
    const { rerender } = render(<Pills value="two" places={{ one: row.one }} />)
    rerender(<Pills value="two" places={row} />)
    rerender(<Pills value="two" places={{ ...row, two: { left: 200, width: 90 } }} />)
    expect(pill('two')).not.toHaveAttribute('data-glide')
  })

  it('can start from a link that was left on the page before', () => {
    render(<Pills value="two" places={row} startFrom={() => '/one'} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'move')
  })
})
```

If jsdom has no `DOMRect`, return a plain object cast to `DOMRect` with `left`, `top`, `width`, `height`.

- [ ] **Step 2: Run it.** Expected: FAIL, module not found.

- [ ] **Step 3: Write `useGlide.ts`**

```ts
import { useLayoutEffect, useRef } from 'react'
import type { RefObject } from 'react'

/** The chosen pill or tab: a pressed button, the current link, or the label of the checked radio. */
const chosenItem = (group: HTMLElement | null) =>
  group?.querySelector("[aria-pressed='true'], [aria-current='page'], input:checked")?.closest<HTMLElement>('button, a, label') ?? null

/**
 * Lets the highlight of a group with one choice glide from the old choice to the new one. Give the group this ref and the
 * class `glide`. The highlight rests in the chosen item by CSS alone; here the new item is only told where to start from,
 * before the browser paints it. On another line, or with no choice before, it fades in instead (see "motion" in global.css).
 *
 * `startFrom` gives the href of the link that was left, for tabs that are drawn anew on the next page.
 */
export function useGlide<T extends HTMLElement>(value: string | number | null, startFrom?: () => string | null): RefObject<T | null> {
  const group = useRef<T>(null)
  const last = useRef<{ value: string | number | null; item: HTMLElement | null } | null>(null)

  // On every render: the items can come later than the choice, and only a changed choice moves anything.
  useLayoutEffect(() => {
    const item = chosenItem(group.current)
    let before = last.current
    last.current = { value, item }
    if (before === null) {
      const href = startFrom?.()
      if (!href) return
      before = { value: null, item: group.current?.querySelector<HTMLElement>(`a[href="${href}"]`) ?? null }
    }
    if (before.value === value || before.item === item) return
    before.item?.removeAttribute('data-glide')
    if (!item) return

    const from = before.item?.isConnected ? before.item.getBoundingClientRect() : null
    const to = item.getBoundingClientRect()
    const sameLine = from !== null && to.width > 0 && Math.abs(from.top - to.top) < to.height / 2
    if (sameLine) {
      item.style.setProperty('--glide-x', `${from.left - to.left}px`)
      item.style.setProperty('--glide-scale', String(from.width / to.width))
    }
    item.dataset.glide = sameLine ? 'move' : 'fade'
  })

  return group
}
```

- [ ] **Step 4: Run the tests.** Expected: PASS.

- [ ] **Step 5: Use it.** The group element gets `ref={group}` and `glide` added to its class.

| Where | `value` |
|---|---|
| `CatalogPage` categories | `categoryId ?? ''` (whatever is empty for "All") |
| `InquiriesPage` status | `dueOnly ? 'due' : (status ?? 'all')` |
| `OrdersPage` status | `status ?? 'all'` |
| `PeriodChips` | `value` |
| `PaymentFields` `.chips` | `form.method \|\| null` |
| `RangeSelector` | `value` |
| `ReportsPage` tabs | `tab` |
| `PurchasingTabs` | `pathname`, with `startFrom` |

Check each file for how "no filter" is held (`undefined`, `null` or `''`): two different choices must never give the same `value`. In `ReportsPage` the hook goes above the early returns for loading and error; its `<nav>` then appears later with the same `value`, which moves nothing.

`RangeSelector`: always `className="btn"`; the pressed look comes from `aria-pressed` (CSS below).

`PurchasingTabs`: Orders and Suppliers are two pages, so the tabs are drawn anew on the other one.

```tsx
import { NavLink, useLocation } from 'react-router-dom'
import type { MouseEvent } from 'react'
import { useGlide } from '@/shared/lib/useGlide'

/** The tab that was just left by a click, for the underline of the tabs on the next page. Read once. */
let leftTab: string | null = null
function takeLeftTab() {
  const left = leftTab
  leftTab = null
  return left
}

/** The two screens of the Purchasing module. */
export function PurchasingTabs() {
  const { pathname } = useLocation()
  const tabs = useGlide<HTMLElement>(pathname, takeLeftTab)

  function leave(event: MouseEvent<HTMLAnchorElement>) {
    // With a modifier key the other tab opens in a new window, and this page stays.
    const stays = event.ctrlKey || event.metaKey || event.shiftKey || event.altKey
    if (!stays && event.currentTarget.getAttribute('href') !== pathname) leftTab = pathname
  }

  return (
    <nav ref={tabs} className="tabs glide" aria-label="Purchasing">
      <NavLink to="/admin/purchasing" end onClick={leave}>
        Orders
      </NavLink>
      <NavLink to="/admin/purchasing/suppliers" onClick={leave}>
        Suppliers
      </NavLink>
    </nav>
  )
}
```

`PurchasingTabs.test.tsx`, with `MemoryRouter` and two routes that each render their own `<PurchasingTabs />` (two different page components): opening a page directly sets no `data-glide`; clicking the other tab sets `data-glide` on it; clicking back does so on the first; opening the page again afterwards by rendering anew sets none.

- [ ] **Step 6: CSS.** `.chip[aria-pressed='true']` and `.chip--choice:has(input:checked)` keep `border-color` and `color` and lose `background`. `.tabs a` loses its `border-bottom` and gets `position: relative`; its height and text position stay (add `padding-bottom: 3px`). `.tabs a[aria-current='page']` keeps only `color`. Then:

```css
/* One choice of several. The chosen item's highlight is its ::after and the surface of every pill its ::before, both below the
   words: a highlight on its way (see "motion") passes over the surfaces and under the words of the pills in between. */
.glide { isolation: isolate; }
.glide > .chip, .glide > .btn { position: relative; background: none; }
.glide > .chip::before, .glide > .btn::before { content: ''; position: absolute; inset: -1px; z-index: -2; border-radius: inherit; background: var(--color-surface); }
.glide > .chip[aria-pressed='true']::after, .glide > .btn[aria-pressed='true']::after, .glide > .chip--choice:has(input:checked)::after { content: ''; position: absolute; inset: -1px; z-index: -1; border-radius: inherit; background: var(--color-primary); }
.glide > .btn[aria-pressed='true'] { border-color: var(--color-primary); color: #fff; }
.glide > .btn[aria-pressed='true']:hover::after { background: var(--color-primary-dark); }
/* A border, not a background: high-contrast mode keeps it. */
.tabs a[aria-current='page']::after { content: ''; position: absolute; right: 0; bottom: 0; left: 0; border-bottom: 3px solid var(--color-primary); }
```

In "motion", before the reduced-motion block:

```css
.glide > .chip, .glide > .btn, .tabs a { transition: color var(--motion-glide) var(--motion-ease); }
.glide > [data-glide]::after { transform-origin: left center; }
.glide > [data-glide='move']::after { animation: glide-move var(--motion-glide) var(--motion-ease); }
.glide > [data-glide='fade']::after { animation: fade-in var(--motion-glide) var(--motion-ease); }
@keyframes glide-move { from { transform: translateX(var(--glide-x)) scaleX(var(--glide-scale)); } }
@keyframes fade-in { from { opacity: 0; } }
```

and inside the reduced-motion block (written with the same selectors, so it wins by coming later):

```css
  .glide > .chip, .glide > .btn, .tabs a { transition: none; }
  .glide > [data-glide='move']::after, .glide > [data-glide='fade']::after { animation: none; }
```

The resting colours, sizes, focus rings, disabled look and the forced-colors rule of `.chip--choice` must be the same as before. The printed report hides `.tabs` and `.btn` already.

- [ ] **Step 7:** run the new tests and those of `catalog`, `inquiries`, `purchasing`, `sales`, `reports`; `npx tsc -b`; `npx eslint .`. A test that reads the class `btn-primary` on a range button reads `aria-pressed` instead.
- [ ] **Step 8: Commit** `feat: the highlight of pills and tabs glides`

---

### Task 3: Loading placeholders

**Files:**
- Create: `frontend/src/shared/lib/useSlow.ts`, `frontend/src/shared/components/Loading.tsx`, `frontend/src/shared/components/Loading.test.tsx`
- Modify: the 21 files in the table below, `global.css`

**Interfaces:**
- Consumes: `--motion-reveal`, `--motion-ease`, `@keyframes fade-in` and the "motion" section.
- Produces: `<Loading label="Loading products…" shape="cards" items={6} />`, `LoadingShape = 'table' | 'cards' | 'list' | 'products' | 'stats' | 'form'`, `useSlow(active: boolean): boolean`, `useReveal(pending: boolean): string | undefined` (the class `reveal`, or nothing).

- [ ] **Step 1: Write the failing test** `Loading.test.tsx`

```tsx
import { act, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Loading } from './Loading'
import { useReveal } from '@/shared/lib/useSlow'

function Page({ pending }: { pending: boolean }) {
  const reveal = useReveal(pending)
  return pending ? <Loading label="Loading products…" shape="cards" items={3} /> : <p className={reveal}>Alcohol</p>
}
const wait = (ms: number) => act(() => vi.advanceTimersByTime(ms))
const shapes = (container: HTMLElement) => container.querySelectorAll('.skeleton__item')

describe('Loading', () => {
  beforeEach(() => void vi.useFakeTimers())
  afterEach(() => void vi.useRealTimers())

  it('says it is loading at once and shows the shapes only after 200 ms, hidden from screen readers', () => {
    const { container } = render(<Page pending />)
    expect(screen.getByRole('status')).toHaveTextContent('Loading products…')
    wait(199)
    expect(shapes(container)).toHaveLength(0)
    wait(1)
    expect(shapes(container)).toHaveLength(3)
    expect(container.querySelector('.skeleton')).toHaveAttribute('aria-hidden', 'true')
  })

  it('fades the content in only when the shapes were seen', () => {
    const slow = render(<Page pending />)
    wait(200)
    slow.rerender(<Page pending={false} />)
    expect(screen.getByText('Alcohol')).toHaveClass('reveal')
    slow.unmount()

    const quick = render(<Page pending />)
    wait(150)
    quick.rerender(<Page pending={false} />)
    wait(500)
    expect(screen.getByText('Alcohol')).not.toHaveClass('reveal')
  })
})
```

- [ ] **Step 2: Run it.** Expected: FAIL, modules not found.

- [ ] **Step 3: Write both files**

`useSlow.ts`:

```ts
import { useEffect, useState } from 'react'

/** Loading that is over sooner than this shows no shapes: they would only flash. */
const SHAPES_AFTER_MS = 200

/** Whether something has been going on long enough to show that it is. Stays true once it has. */
export function useSlow(active: boolean): boolean {
  const [slow, setSlow] = useState(false)
  useEffect(() => {
    if (!active) return
    const timer = setTimeout(() => setSlow(true), SHAPES_AFTER_MS)
    return () => clearTimeout(timer)
  }, [active])
  return slow
}

/** The class for content that takes the place of loading shapes: it fades in, but only when the shapes were on screen. */
export function useReveal(pending: boolean): string | undefined {
  const slow = useSlow(pending)
  return slow && !pending ? 'reveal' : undefined
}
```

`Loading.tsx`:

```tsx
import { useSlow } from '@/shared/lib/useSlow'

export type LoadingShape = 'table' | 'cards' | 'list' | 'products' | 'stats' | 'form'

/** The layout classes are those of the real content, so the shapes take about its place at every width. */
const layouts: Record<LoadingShape, { group: string; item: string; items: number; lines: string[] }> = {
  table: { group: 'skeleton__table', item: 'skeleton__row', items: 6, lines: ['title', 'text', 'text', 'text'] },
  cards: { group: 'list-grid', item: 'card stack', items: 6, lines: ['title', 'text', 'text'] },
  list: { group: 'stack', item: 'card stack', items: 4, lines: ['title', 'text', 'text'] },
  products: { group: 'grid', item: 'card stack', items: 10, lines: ['image', 'title', 'text'] },
  stats: { group: 'grid grid--stats', item: 'card stack', items: 6, lines: ['text', 'title'] },
  form: { group: 'card stack', item: 'skeleton__field', items: 5, lines: ['text', 'input'] },
}

interface LoadingProps {
  /** What a screen reader says, e.g. "Loading products…". */
  label: string
  shape: LoadingShape
  /** How many rows, cards or fields, when the usual number does not fit. */
  items?: number
}

/** A first load: the words for a screen reader at once, and grey shapes for the eye when it takes a moment. */
export function Loading({ label, shape, items }: LoadingProps) {
  const shown = useSlow(true)
  const layout = layouts[shape]
  return (
    <div className="skeleton-area">
      <p role="status" className="sr-only">
        {label}
      </p>
      {shown && (
        <div className={`skeleton ${layout.group}`} aria-hidden="true">
          {Array.from({ length: items ?? layout.items }, (_, item) => (
            <div key={item} className={`skeleton__item ${layout.item}`}>
              {layout.lines.map((line, index) => (
                <span key={index} className={`skeleton__line skeleton__line--${line}`} />
              ))}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 4: CSS**, after the `.sr-only` rule:

```css
/* ---- loading shapes: the page's own layout classes with grey blocks in place of the words ---- */
.skeleton-area { position: relative; }
.skeleton__line { display: block; border-radius: 6px; background: #e1e7ec; }
.skeleton__line--title { width: 60%; height: 1.125rem; }
.skeleton__line--text { width: 85%; height: 0.875rem; }
.skeleton__line--input { width: 100%; height: 44px; border-radius: 8px; }
.skeleton__line--image { width: 100%; height: auto; aspect-ratio: 1; border-radius: 8px; }
.skeleton__field { display: grid; gap: 0.375rem; }
.skeleton__field .skeleton__line--text { width: 8rem; }
.skeleton__table { border: 1px solid var(--color-border); border-radius: var(--radius); background: var(--color-surface); }
.skeleton__row { display: grid; grid-template-columns: 2fr 1fr 1fr 1fr; gap: 1rem; align-items: center; min-height: 3.5rem; padding: 0.5rem 0.75rem; }
.skeleton__row + .skeleton__row { border-top: 1px solid var(--color-border); }
/* Below 720px the tables are cards (see WIDE_TABLE), so their shapes are too. */
@media (max-width: 719px) {
  .skeleton__table { display: grid; gap: 0.75rem; border: 0; background: none; }
  .skeleton__row { grid-template-columns: minmax(0, 1fr); gap: 0.75rem; padding: 1rem; border: 1px solid var(--color-border); border-radius: var(--radius); background: var(--color-surface); }
}
@media (forced-colors: active) { .skeleton__line { border: 1px solid GrayText; } }
```

In "motion": `.reveal { animation: fade-in var(--motion-reveal) var(--motion-ease); }`, and in the reduced-motion block `.reveal { animation: none; }`. Give the image line the ratio the real product card's photo has.

- [ ] **Step 5: Use it in every place below.** The status words stay as they are in each file. `const reveal = useReveal(<the same condition that shows Loading>)` goes above any early return; its class goes on the content only, never on an error or an empty message. Where the content is a fragment (`<>…</>`) inside a `.stack`, the fragment becomes `<div className={reveal ? 'stack reveal' : 'stack'}>`; where it is one element, the class is added to that element; where a whole component is returned, it is wrapped in `<div className={reveal}>`. Check that no CSS rule or test counts on the direct parent.

| File | Shape |
|---|---|
| `audit/AuditLogPage` | table |
| `catalog/CatalogPage` | products |
| `catalog/ProductDetailPage` | form |
| `dashboard/DashboardPage` | stats, `items={10}` |
| `inquiries/InquiriesPage` | list |
| `products/ProductFormPage` (edit) | form |
| `products/ProductsPage` | cards |
| `purchasing/OrderFormPage` (edit) | form |
| `purchasing/OrderPage` | form |
| `purchasing/OrdersPage` | cards |
| `purchasing/SuppliersPage` | table |
| `reports/ReportSection` | table |
| `reports/ReportsPage` | table |
| `roles/RolesPage` | form |
| `sales/CashCountHistory` | table |
| `sales/CashCountPage` | form |
| `sales/MarkSoldModal` | form, `items={3}` |
| `sales/SalePage` | form |
| `sales/SalesPage` | table |
| `sales/SalesSummary` | stats, `items={3}` |
| `settings/SystemConfigPage` | table |
| `users/UsersPage` | table |

`DashboardPage` and `ReportsPage` return only the loading line today: their `<h1>` ("Dashboard", "Reports") must be on screen during loading, in the same element tree as afterwards, so it neither fades nor is drawn anew. Their error messages stay as they are. `app/ProtectedRoute` and "Uploading…" are not touched. In `ReportSection` a shape is drawn inside the report's own card: that is fine.

- [ ] **Step 6: Existing tests.** The words are still there, so most tests pass. A test that waited for the heading "Dashboard" or "Reports" as the sign that loading was over waits for something in the content instead.
- [ ] **Step 7:** run every front-end test: `npx vitest run --maxWorkers=3`; `npx tsc -b`; `npx eslint .`. All pass.
- [ ] **Step 8: Commit** `feat: loading placeholders in the shape of what comes`

---

### Task 4: Panels and windows open from their button

**Files:**
- Create: `frontend/src/shared/lib/openFrom.ts`, `frontend/src/shared/lib/openFrom.test.ts`
- Modify: `frontend/src/shared/components/Modal.tsx`, `Modal.test.tsx`, `global.css`

**Interfaces:**
- Consumes: `--motion-panel`, `--motion-window`, `--motion-ease`, `@keyframes fade-in`, the "motion" section.
- Produces: `openingShift(opener: DOMRect, dialog: DOMRect, viewport: { width: number; height: number }): { x: number; y: number } | null`.

- [ ] **Step 1: Write the failing tests** `openFrom.test.ts`

```ts
import { describe, expect, it } from 'vitest'
import { openingShift } from './openFrom'

const rect = (left: number, top: number, width: number, height: number) =>
  ({ left, top, width, height, right: left + width, bottom: top + height }) as DOMRect
const viewport = { width: 1000, height: 800 }
// Its centre is at (500, 300).
const dialog = rect(250, 100, 500, 400)

describe('openingShift', () => {
  it('points from the middle of the window to the button, at most 24 px', () => {
    expect(openingShift(rect(880, 290, 40, 20), dialog, viewport)).toEqual({ x: 24, y: 0 })
    expect(openingShift(rect(480, 0, 40, 20), dialog, viewport)).toEqual({ x: 0, y: -24 })
    const corner = openingShift(rect(780, 580, 40, 40), dialog, viewport)!
    expect(Math.hypot(corner.x, corner.y)).toBeCloseTo(24, 0)
  })

  it('goes no further than a button that is nearer', () => {
    expect(openingShift(rect(490, 300, 40, 20), dialog, viewport)).toEqual({ x: 10, y: 10 })
  })

  it('never starts below the bottom of the screen, which would show a scrollbar for a moment', () => {
    expect(openingShift(rect(480, 780, 40, 20), rect(250, 100, 500, 690), viewport)).toEqual({ x: 0, y: 10 })
    expect(openingShift(rect(480, 780, 40, 20), rect(250, 100, 500, 900), viewport)).toEqual({ x: 0, y: 0 })
  })

  it('is null for a button that is not on screen or has no size', () => {
    expect(openingShift(rect(0, -50, 40, 20), dialog, viewport)).toBeNull()
    expect(openingShift(rect(1100, 300, 40, 20), dialog, viewport)).toBeNull()
    expect(openingShift(rect(0, 0, 0, 0), dialog, viewport)).toBeNull()
  })
})
```

Add to `Modal.test.tsx`: with an opener whose `getBoundingClientRect` gives a place on screen, the dialog has `data-opens-from` and both `--open-x` and `--open-y`; the opener is `returnFocusTo` when given, otherwise the element that had focus; with an opener without a size it has none of the three; new children in an open dialog do not set them again (change the opener's place, rerender, the values stay).

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Write `openFrom.ts`**

```ts
/** A window starts at most this far from its place. */
const MAX_SHIFT = 24

/**
 * How far from its place a window starts so that it seems to come from its button, or null when there is no button to be
 * seen. It never starts below the bottom of the screen: that would show a scrollbar for a moment.
 */
export function openingShift(opener: DOMRect, dialog: DOMRect, viewport: { width: number; height: number }): { x: number; y: number } | null {
  const seen = opener.width > 0 && opener.height > 0 && opener.right > 0 && opener.bottom > 0 && opener.left < viewport.width && opener.top < viewport.height
  if (!seen) return null
  const x = opener.left + opener.width / 2 - (dialog.left + dialog.width / 2)
  const y = opener.top + opener.height / 2 - (dialog.top + dialog.height / 2)
  const part = Math.min(1, MAX_SHIFT / Math.max(1, Math.hypot(x, y)))
  const room = Math.max(0, viewport.height - dialog.bottom)
  return { x: Math.round(x * part), y: Math.min(Math.round(y * part), room) }
}
```

- [ ] **Step 4: Use it in `Modal.tsx`**, above the focus effect:

```tsx
  // Once, before the first paint and before focus moves in: the window starts a little towards the button that opened it.
  // Without a button to be seen it only fades (see "motion" in global.css).
  useLayoutEffect(() => {
    const dialog = dialogRef.current
    const opener = returnFocusTo?.current ?? document.activeElement
    if (!dialog || !opener) return
    const shift = openingShift(opener.getBoundingClientRect(), dialog.getBoundingClientRect(), {
      width: window.innerWidth,
      height: window.innerHeight,
    })
    if (!shift) return
    dialog.style.setProperty('--open-x', `${shift.x}px`)
    dialog.style.setProperty('--open-y', `${shift.y}px`)
    dialog.dataset.opensFrom = 'button'
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only when it opens
  }, [])
```

`document.activeElement` can be `<body>` (no button): treat it as no opener. Drop the eslint comment if the rule is not on. Nothing in the focus, Escape, Tab and scroll-lock code changes.

- [ ] **Step 5: CSS**, in "motion" before the reduced-motion block:

```css
/* Panels grow from their button; windows fade in with the page behind them and settle from a little towards their button.
   All of them close at once. */
.datepicker__popup, .bell__panel { transform-origin: top left; animation: panel-in var(--motion-panel) var(--motion-ease); }
.bell__panel { transform-origin: top right; }
.filters__date--end .datepicker__popup { transform-origin: top right; }
.modal-backdrop { animation: fade-in var(--motion-window) var(--motion-ease); }
@media (min-width: 720px) {
  .modal[data-opens-from] { animation: window-in var(--motion-window) var(--motion-ease); }
}
@media (max-width: 719px) {
  .filters__date--end .datepicker__popup { transform-origin: top left; }
}
@supports (appearance: base-select) {
  .field select::picker(select) { transform-origin: top; animation: panel-in var(--motion-panel) var(--motion-ease); }
}
@keyframes panel-in { from { opacity: 0; transform: scale(0.96); } }
@keyframes window-in { from { transform: translate(var(--open-x), var(--open-y)) scale(0.96); } }
```

On the widths where `.bell__panel` is `position: fixed` (find its media query) its origin is `top`. In the reduced-motion block:

```css
  .datepicker__popup, .bell__panel, .modal-backdrop, .modal[data-opens-from] { animation: none; }
```

and there, in its own `@supports (appearance: base-select)`, `.field select::picker(select) { animation: none; }` (a selector the browser does not know would drop a shared rule).

- [ ] **Step 6:** run `openFrom`, `Modal`, `DatePicker` and the `notifications`, `sales`, `users`, `purchasing` tests; `npx tsc -b`; `npx eslint .`.
- [ ] **Step 7: Commit** `feat: panels and windows open from their button`

---

### Task 5: Documentation

**Files:**
- Modify: `docs/architecture/frontend.md`, `docs/testing/phase1-manual-test-plan.md`

- [ ] **Step 1: `frontend.md`.** Add `Loading` to the list of shared components and `useGlide`, `useSlow`, `openFrom` to the shared library list. Add a short section **Motion**: where the times are, only `transform` and `opacity`, reduced motion in CSS at the end of the section, what each shared piece does and how a screen uses it, closing is immediate and why, toggle or checkbox ("is this on or off?" is a toggle, ticking several from a list a checkbox). Read the code first; describe what it does, not this plan.
- [ ] **Step 2: Manual test plan.** For the nine toggles "tick", "untick" and "checkbox" become "turn on", "turn off" and "toggle"; the Roles cases keep "tick". Add a section **Motion (MO)** in the format of the neighbouring sections with cases for: each pill group and both tab bars; a wrapped pill row on a phone; Paid by's first pick; loading shapes on a slowed connection (browser tools, "Slow 4G") for a table, a card list, the shop and the dashboard; no flash on a fast one; calendar, notification panel and dropdown; a window from a button at each side of the screen, and on a phone; Escape and typing during the opening; toggles with mouse, keyboard and phone, and that a form's toggle is only saved with **Save**; everything with reduced motion on (Windows: Settings > Accessibility > Visual effects > Animation effects); the printed slip and report unchanged. Add its row to the sign-off table.
- [ ] **Step 3: Commit** `docs: motion effects`
