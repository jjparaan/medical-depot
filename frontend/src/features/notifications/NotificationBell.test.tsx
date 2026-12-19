import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { NotificationBell } from './NotificationBell'
import type { Notifications } from './types'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const NOTIFICATIONS = 'GET /api/notifications'

const counts = (overrides: Partial<Notifications> = {}): Notifications => ({
  expired: 3,
  expiringSoon: 5,
  lowStock: 4,
  followUpsDue: 2,
  expiryAlertDays: 90,
  ...overrides,
})

function renderBell(data: Notifications | (() => Notifications) = counts(), role: Parameters<typeof signedIn>[0] = 'Owner') {
  const api = mockApi({ ...signedIn(role), [NOTIFICATIONS]: () => (typeof data === 'function' ? data() : data) })
  renderRoute(
    <>
      <NotificationBell />
      <Link to="/elsewhere">Elsewhere</Link>
      <p>Page text</p>
    </>,
    { path: '*', url: '/' },
  )
  return api
}

afterEach(() => {
  vi.useRealTimers()
})

describe('NotificationBell button', () => {
  it('is named with the real alert count and shows the total as a badge', async () => {
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 14 alerts' })

    expect(button).toHaveTextContent('14')
    expect(button).toHaveAttribute('type', 'button')
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveAttribute('aria-controls', 'notifications-panel')
  })

  it('says "1 alert" in the singular', async () => {
    renderBell(counts({ expired: 1, expiringSoon: 0, lowStock: 0, followUpsDue: 0 }))

    expect(await screen.findByRole('button', { name: 'Notifications, 1 alert' })).toBeInTheDocument()
  })

  it('caps the badge at 99+ while the name keeps the real count', async () => {
    renderBell(counts({ expired: 60, expiringSoon: 50, lowStock: 4, followUpsDue: 2 }))

    const button = await screen.findByRole('button', { name: 'Notifications, 116 alerts' })

    expect(button).toHaveTextContent('99+')
    expect(button).not.toHaveTextContent('116')
  })

  it('hides the badge and drops the count from the name when there are no alerts', async () => {
    renderBell(counts({ expired: 0, expiringSoon: 0, lowStock: 0, followUpsDue: 0 }))

    const button = await screen.findByRole('button', { name: 'Notifications' })

    expect(button.textContent).toBe('')
  })

  it('adds only the groups the user may see to the total', async () => {
    renderBell(counts({ expired: null, expiringSoon: null, lowStock: 4, followUpsDue: 2 }))

    expect(await screen.findByRole('button', { name: 'Notifications, 6 alerts' })).toBeInTheDocument()
  })

  it('is not rendered when every group is null', async () => {
    const api = renderBell(counts({ expired: null, expiringSoon: null, lowStock: null, followUpsDue: null }))

    await waitFor(() => expect(api.callsTo(NOTIFICATIONS)).toHaveLength(1))

    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
  })

  it('is not rendered, and asks for nothing, without the products or inquiries permission', async () => {
    const api = renderBell(counts(), 'Investor')

    await screen.findByText('Page text')
    await waitFor(() => expect(api.callsTo('GET /api/auth/me')).toHaveLength(1))

    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(0)
  })
})

describe('NotificationBell panel', () => {
  it('opens a region with one link per alert group, pointing at the filtered page', async () => {
    const user = userEvent.setup()
    renderBell()

    const button = await screen.findByRole('button', { name: 'Notifications, 14 alerts' })
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    await user.click(button)

    const panel = screen.getByRole('region', { name: 'Notifications' })
    expect(button).toHaveAttribute('aria-expanded', 'true')
    expect(panel).toHaveAttribute('id', 'notifications-panel')
    expect(screen.getByRole('link', { name: '3 batches expired' })).toHaveAttribute('href', '/admin/products?expiry=expired')
    expect(screen.getByRole('link', { name: '5 batches expiring within 90 days' })).toHaveAttribute('href', '/admin/products?expiry=soon')
    expect(screen.getByRole('link', { name: '4 products low on stock' })).toHaveAttribute('href', '/admin/products?lowStock=1')
    expect(screen.getByRole('link', { name: '2 follow-ups due' })).toHaveAttribute('href', '/admin/inquiries?followUp=due')
  })

  it('uses the singular for a count of one and the configured alert window', async () => {
    const user = userEvent.setup()
    renderBell(counts({ expired: 1, expiringSoon: 1, lowStock: 1, followUpsDue: 1, expiryAlertDays: 30 }))

    await user.click(await screen.findByRole('button', { name: 'Notifications, 4 alerts' }))

    expect(screen.getByRole('link', { name: '1 batch expired' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '1 batch expiring within 30 days' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '1 product low on stock' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '1 follow-up due' })).toBeInTheDocument()
  })

  it('hides a row whose count is zero', async () => {
    const user = userEvent.setup()
    renderBell(counts({ expired: 0, followUpsDue: 0 }))

    await user.click(await screen.findByRole('button', { name: 'Notifications, 9 alerts' }))

    expect(screen.getAllByRole('link')).toHaveLength(3) // two alert rows + the "Elsewhere" link outside the bell
    expect(screen.queryByRole('link', { name: /expired/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /follow-up/ })).not.toBeInTheDocument()
  })

  it('does not show a group the user may not see', async () => {
    const user = userEvent.setup()
    renderBell(counts({ expired: null, expiringSoon: null }))

    await user.click(await screen.findByRole('button', { name: 'Notifications, 6 alerts' }))

    expect(screen.queryByRole('link', { name: /batch/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: '4 products low on stock' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '2 follow-ups due' })).toBeInTheDocument()
  })

  it('says everything is fine when every count is zero', async () => {
    const user = userEvent.setup()
    renderBell(counts({ expired: 0, expiringSoon: 0, lowStock: 0, followUpsDue: 0 }))

    await user.click(await screen.findByRole('button', { name: 'Notifications' }))

    expect(screen.getByText("You're all caught up.")).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Notifications' }).querySelector('a')).toBeNull()
  })

  it('closes on Escape and gives focus back to the bell', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 14 alerts' })
    await user.click(button)

    await user.keyboard('{Escape}')

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveFocus()
  })

  it('closes when the user presses outside it, but not when pressing inside', async () => {
    const user = userEvent.setup()
    renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 14 alerts' }))

    await user.click(screen.getByRole('region', { name: 'Notifications' }))
    expect(screen.getByRole('region', { name: 'Notifications' })).toBeInTheDocument()

    await user.click(screen.getByText('Page text'))
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })

  it('closes when the bell is pressed again', async () => {
    const user = userEvent.setup()
    renderBell()
    const button = await screen.findByRole('button', { name: 'Notifications, 14 alerts' })

    await user.click(button)
    await user.click(button)

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })

  it('closes when a link is followed', async () => {
    const user = userEvent.setup()
    renderBell()
    await user.click(await screen.findByRole('button', { name: 'Notifications, 14 alerts' }))

    await user.click(screen.getByRole('link', { name: '4 products low on stock' }))

    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
  })
})

describe('NotificationBell refresh', () => {
  it('asks again every 60 seconds and shows the new numbers', async () => {
    let current = counts({ expired: 1, expiringSoon: 0, lowStock: 0, followUpsDue: 0 })
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    const api = renderBell(() => current)
    await screen.findByRole('button', { name: 'Notifications, 1 alert' })
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(1)

    current = counts({ expired: 4, expiringSoon: 0, lowStock: 0, followUpsDue: 0 })
    await vi.advanceTimersByTimeAsync(60_000)

    expect(await screen.findByRole('button', { name: 'Notifications, 4 alerts' })).toBeInTheDocument()
    expect(api.callsTo(NOTIFICATIONS)).toHaveLength(2)
  })
})
