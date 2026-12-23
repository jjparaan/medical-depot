import { useQuery } from '@tanstack/react-query'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api } from '@/shared/api/client'
import { NotificationBell } from './NotificationBell'
import type { NotificationItem, NotificationKey, Notifications } from './types'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const NOTIFICATIONS = 'GET /api/notifications'
const READ = 'POST /api/notifications/read'
const READ_ALL = 'POST /api/notifications/read-all'

const item = (overrides: Partial<NotificationItem> = {}): NotificationItem => ({
  kind: 'low-stock',
  subjectId: 'p3',
  read: false,
  productId: 'p3',
  productName: 'Vitamin C',
  lotNumber: null,
  days: null,
  quantity: 4,
  reorderLevel: 10,
  customerName: null,
  ...overrides,
})

const expired = item({ kind: 'batch-expired', subjectId: 'b1', productId: 'p1', productName: 'Paracetamol', lotNumber: 'PCM-1', days: 3, quantity: 40, reorderLevel: null })
const soon = item({ kind: 'batch-soon', subjectId: 'b2', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-9', days: 0, quantity: 20, reorderLevel: null })
const low = item({ kind: 'low-stock', subjectId: 'p3', productId: 'p3', productName: 'Vitamin C', quantity: 0, reorderLevel: 10 })
const followUp = item({
  kind: 'follow-up', subjectId: 'i1', read: true, productId: null, productName: null, quantity: null, reorderLevel: null, customerName: 'Maria Santos', days: 2,
})

function feed(items: NotificationItem[], overrides: Partial<Notifications> = {}): Notifications {
  return { items, unreadCount: items.filter((i) => !i.read).length, totalCount: items.length, ...overrides }
}

/** An in-memory bell API: GET answers the current list and the two POSTs mark items read the way the server does. */
function bellServer(initial: Notifications) {
  let data = initial
  const sameKey = (i: NotificationItem, k: NotificationKey) => i.kind === k.kind && i.subjectId === k.subjectId
  return {
    set: (next: Notifications) => {
      data = next
    },
    routes: {
      [NOTIFICATIONS]: () => data,
      [READ]: (request: MockRequest) => {
        const keys = (request.body as { items: NotificationKey[] }).items
        const items = data.items.map((i) => (keys.some((k) => sameKey(i, k)) ? { ...i, read: true } : i))
        data = { ...data, items, unreadCount: items.filter((i) => !i.read).length }
        return new Response(null, { status: 204 })
      },
      [READ_ALL]: () => {
        data = { ...data, items: data.items.map((i) => ({ ...i, read: true })), unreadCount: 0 }
        return new Response(null, { status: 204 })
      },
    },
  }
}

function renderBell(
  initial: Notifications = feed([expired, soon, low, followUp]),
  role: Parameters<typeof signedIn>[0] = 'Owner',
  extra: Parameters<typeof mockApi>[0] = {},
) {
  const server = bellServer(initial)
  const api = mockApi({ ...signedIn(role), ...server.routes, ...extra })
  renderRoute(
    <>
      <NotificationBell />
      <Link to="/elsewhere">Elsewhere</Link>
      <p>Page text</p>
    </>,
    { path: '*', url: '/' },
  )
  return { api, server }
}

const panel = () => screen.getByRole('region', { name: 'Notifications' })

afterEach(() => {
  vi.useRealTimers()
})

const fresh = item({
  kind: 'new-inquiry', subjectId: 'i9', productId: null, productName: null, quantity: null, reorderLevel: null, customerName: 'Liza Cruz',
})

/** Stands in for the Inquiries page: a cached query under its key. */
function InquiriesProbe() {
  useQuery({ queryKey: ['admin', 'inquiries', 'probe'], queryFn: () => api<unknown>('/probe'), staleTime: Infinity })
  return null
}

describe('NotificationBell new inquiry', () => {
  it('names the customer, links to the New list and refreshes the cached inquiries when clicked', async () => {
    const user = userEvent.setup()
    const server = bellServer(feed([fresh]))
    const mock = mockApi({ ...signedIn('Owner'), ...server.routes, 'GET /api/probe': () => ({}) })
    renderRoute(
      <>
        <NotificationBell />
        <InquiriesProbe />
      </>,
      { path: '*', url: '/' },
    )
    await user.click(await screen.findByRole('button', { name: 'Notifications, 1 unread' }))
    const row = screen.getByRole('link', { name: 'New inquiry from Liza Cruz (unread)' })
    expect(row).toHaveAttribute('href', '/admin/inquiries?status=New')
    await waitFor(() => expect(mock.callsTo('GET /api/probe')).toHaveLength(1))

    await user.click(row)

    await waitFor(() => expect(mock.callsTo('GET /api/probe')).toHaveLength(2))
  })
})

describe('NotificationBell button', () => {
  it('is named with the unread count and shows it as the badge', async () => {
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    expect(button).toHaveTextContent('3')
    expect(button).toHaveAttribute('type', 'button')
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveAttribute('aria-controls', 'notifications-panel')
  })

  it('caps the badge at 99+ while the name keeps the real count', async () => {
    renderBell(feed([expired], { unreadCount: 120, totalCount: 120 }))

    const button = await screen.findByRole('button', { name: 'Notifications, 120 unread' })

    expect(button).toHaveTextContent('99+')
    expect(button).not.toHaveTextContent('120')
  })

  it('has no badge and no count in its name when nothing is unread', async () => {
    renderBell(feed([followUp]))

    const button = await screen.findByRole('button', { name: 'Notifications' })

    expect(button.textContent).toBe('')
  })

  it('is not rendered, and asks for nothing, without the products or inquiries permission', async () => {
    const { api } = renderBell(feed([low]), 'Investor')

    await screen.findByText('Page text')
    await waitFor(() => expect(api.callsTo('GET /api/auth/me')).toHaveLength(1))

    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(0)
  })
})

describe('NotificationBell panel', () => {
  it('lists one row per notification, in the order sent, each linking to its page', async () => {
    const user = userEvent.setup()
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    await user.click(button)

    expect(button).toHaveAttribute('aria-expanded', 'true')
    expect(panel()).toHaveAttribute('id', 'notifications-panel')
    expect(within(panel()).getByRole('heading', { name: 'Notifications' })).toBeInTheDocument()
    expect(within(panel()).getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual([
      '/admin/products/p1',
      '/admin/products/p2',
      '/admin/products/p3',
      '/admin/inquiries?followUp=due',
    ])
    expect(screen.getByRole('link', { name: 'Paracetamol: lot PCM-1 expired 3 days ago (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-9 expires today (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' })).toBeInTheDocument()
  })

  it('uses the singular and the other wordings', async () => {
    const user = userEvent.setup()
    renderBell(
      feed([
        item({ kind: 'batch-expired', subjectId: 'b1', productId: 'p1', productName: 'Paracetamol', lotNumber: 'PCM-1', days: 1, read: true }),
        item({ kind: 'batch-soon', subjectId: 'b2', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-9', days: 1, read: true }),
        item({ kind: 'batch-soon', subjectId: 'b3', productId: 'p2', productName: 'Amoxicillin', lotNumber: 'AMX-10', days: 30, read: true }),
        item({ kind: 'low-stock', subjectId: 'p3', productId: 'p3', productName: 'Vitamin C', quantity: 4, reorderLevel: 10, read: true }),
        item({ kind: 'follow-up', subjectId: 'i1', productId: null, productName: null, customerName: 'Juan Dela Cruz', days: 0, read: true }),
        item({ kind: 'follow-up', subjectId: 'i2', productId: null, productName: null, customerName: 'Ana Reyes', days: 1, read: true }),
      ]),
    )

    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    expect(screen.getByRole('link', { name: 'Paracetamol: lot PCM-1 expired 1 day ago' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-9 expires in 1 day' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Amoxicillin: lot AMX-10 expires in 30 days' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Vitamin C: 4 left (reorder at 10)' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Juan Dela Cruz, due today' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Call back Ana Reyes, 1 day overdue' })).toBeInTheDocument()
  })

  it('shades unread rows and leaves read rows plain', async () => {
    const user = userEvent.setup()
    renderBell()

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    const unread = screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' }).closest('li')
    const read = screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' }).closest('li')
    expect(unread).toHaveClass('bell__item', 'bell__item--unread')
    expect(unread?.querySelector('.bell__dot')).not.toBeNull()
    expect(read).toHaveClass('bell__item')
    expect(read).not.toHaveClass('bell__item--unread')
  })

  it('marks a clicked row read at once, before the server answers, posts it and closes', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    const { api } = renderBell(undefined, 'Owner', {
      [READ]: () =>
        new Promise<Response>((resolve) => {
          answer = resolve
        }),
    })
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))
    const row = screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' })
    expect(row).toHaveAttribute('href', '/admin/products/p3')

    await user.click(row)

    expect(await screen.findByRole('button', { name: 'Notifications, 2 unread' })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo(READ)).toHaveLength(1)
    expect(api.callsTo(READ)[0].body).toEqual({ items: [{ kind: 'low-stock', subjectId: 'p3' }] })
    answer(new Response(null, { status: 204 }))
    await waitFor(() => expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2)) // synced with the server once it answered
  })

  it('shows a clicked row as read when the bell is opened again', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    await user.click(button)
    await user.click(screen.getByRole('link', { name: 'Vitamin C: out of stock (unread)' }))
    await waitFor(() => expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2))

    await user.click(button)

    expect(screen.getByRole('link', { name: 'Vitamin C: out of stock' }).closest('li')).not.toHaveClass('bell__item--unread')
    expect(button).toHaveAccessibleName('Notifications, 2 unread')
  })

  it('posts nothing for a row that is already read, and still follows it', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(screen.getByRole('link', { name: 'Call back Maria Santos, 2 days overdue' }))

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo(READ)).toHaveLength(0)
  })

  it('Mark all as read marks every row read, clears the badge, calls the API once and keeps the panel open', async () => {
    const user = userEvent.setup()
    const { api } = renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(screen.getByRole('button', { name: 'Mark all as read' }))

    expect(await screen.findByRole('button', { name: 'Notifications' })).toHaveAttribute('aria-expanded', 'true')
    expect(panel().querySelector('.bell__item--unread')).toBeNull()
    expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled()
    expect(api.callsTo(READ_ALL)).toHaveLength(1)
  })

  it('moves focus to the panel heading when Mark all as read is used, so it does not fall to the page', async () => {
    const user = userEvent.setup()
    renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(screen.getByRole('button', { name: 'Mark all as read' }))

    expect(await screen.findByRole('button', { name: 'Mark all as read' })).toBeDisabled()
    expect(within(panel()).getByRole('heading', { name: 'Notifications' })).toHaveFocus()
  })

  it('sends one request when Mark all as read is clicked again while the first is still pending', async () => {
    const user = userEvent.setup()
    let release: () => void = () => {}
    const held = new Promise<void>((resolve) => {
      release = resolve
    })
    const { api, server } = renderBell(feed([expired, soon, low, followUp]), 'Owner', {
      [READ_ALL]: async () => {
        await held
        server.set(feed([expired, soon, low, followUp].map((i) => ({ ...i, read: true }))))
        return new Response(null, { status: 204 })
      },
    })
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))
    const markAll = screen.getByRole('button', { name: 'Mark all as read' })

    await user.click(markAll)
    await user.click(markAll)
    await user.click(markAll)

    expect(api.callsTo(READ_ALL)).toHaveLength(1)
    expect(markAll).toBeDisabled()
    release()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Notifications' })).toBeInTheDocument())
    expect(api.callsTo(READ_ALL)).toHaveLength(1)
  })

  it('disables Mark all as read when nothing is unread', async () => {
    const user = userEvent.setup()
    const { api } = renderBell(feed([followUp]))
    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    const markAll = screen.getByRole('button', { name: 'Mark all as read' })
    expect(markAll).toBeDisabled()
    await user.click(markAll)
    expect(api.callsTo(READ_ALL)).toHaveLength(0)
  })

  it('says "No new notifications" under a slashed-eye icon when there is nothing', async () => {
    const user = userEvent.setup()
    renderBell(feed([]))

    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    expect(within(panel()).getByText('No new notifications')).toBeInTheDocument()
    expect(panel().querySelector('svg.bell__empty-icon')).not.toBeNull()
    expect(panel().querySelector('a')).toBeNull()
    expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled()
  })

  it('says how many it is not showing when the server capped the list', async () => {
    const user = userEvent.setup()
    const many = Array.from({ length: 50 }, (_, n) => item({ subjectId: `p${n}`, productId: `p${n}`, productName: `Product ${n}` }))
    renderBell(feed(many, { unreadCount: 75, totalCount: 75 }))

    await user.click(await screen.findByRole('button', { name: 'Notifications, 75 unread' }))

    expect(screen.getByText('Showing the first 50 of 75')).toBeInTheDocument()
    expect(within(panel()).getAllByRole('listitem')).toHaveLength(50)
  })

  it('has no such note when every notification is listed', async () => {
    const user = userEvent.setup()
    renderBell()

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    expect(screen.queryByText(/Showing the first/)).not.toBeInTheDocument()
  })

  it('closes on Escape and gives focus back to the bell', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })
    await user.click(button)

    await user.keyboard('{Escape}')

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveFocus()
  })

  it('closes when the user presses outside it, but not when pressing inside', async () => {
    const user = userEvent.setup()
    renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))

    await user.click(panel())
    expect(panel()).toBeInTheDocument()

    await user.click(screen.getByText('Page text'))
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })

  it('closes when the bell is pressed again', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    await user.click(button)
    await user.click(button)

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })
})

describe('NotificationBell refresh', () => {
  it('asks again every 60 seconds and shows the new count', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    const { api, server } = renderBell(feed([low]))
    await screen.findByRole('button', { name: 'Notifications, 1 unread' })
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(1)

    server.set(feed([expired, soon, low]))
    await vi.advanceTimersByTimeAsync(60_000)

    expect(await screen.findByRole('button', { name: 'Notifications, 3 unread' })).toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2)
  })
})
