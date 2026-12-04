import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Inquiry } from '../../api/types'
import { signedIn } from '../../test/auth'
import { paged } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const INQUIRIES = 'GET /api/admin/inquiries'

const inquiry = (overrides: Partial<Inquiry> = {}): Inquiry => ({
  id: 'i1',
  customerName: 'Maria Santos',
  phone: '0917 123 4567',
  email: 'maria@example.com',
  message: 'Is it available today?',
  status: 'New',
  createdAt: '2026-03-01T10:00:00Z',
  items: [
    { productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, isPrescriptionOnly: false },
    { productId: 'p2', productName: 'Amoxicillin 500mg', quantity: 2, isPrescriptionOnly: true },
  ],
  ...overrides,
})

const lastParams = (api: ReturnType<typeof mockApi>) => {
  const calls = api.callsTo(INQUIRIES)
  return calls[calls.length - 1].url.searchParams
}

describe('InquiriesPage', () => {
  it('shows new inquiries by default with contact details and items', async () => {
    const api = mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([inquiry()], { pageSize: 20 }) })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Inquiries' })
    expect(lastParams(api).get('status')).toBe('New')
    expect(within(list).getByText('Maria Santos')).toBeInTheDocument()
    expect(within(list).getByRole('link', { name: '0917 123 4567' })).toHaveAttribute('href', 'tel:09171234567')
    expect(within(list).getByRole('link', { name: 'maria@example.com' })).toHaveAttribute('href', 'mailto:maria@example.com')
    expect(within(list).getByText('Is it available today?')).toBeInTheDocument()
    expect(within(list).getByText(/1 × Digital BP Monitor/)).toBeInTheDocument()
    expect(within(list).getByText(/2 × Amoxicillin 500mg/)).toBeInTheDocument()
    expect(within(list).getByText('Rx')).toBeInTheDocument()
  })

  it('filters by status', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([inquiry()]) })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Inquiries' })

    await user.click(screen.getByRole('button', { name: 'Contacted' }))
    await waitFor(() => expect(lastParams(api).get('status')).toBe('Contacted'))
    expect(screen.getByRole('button', { name: 'Contacted' })).toHaveAttribute('aria-pressed', 'true')

    await user.click(screen.getByRole('button', { name: 'All' }))
    await waitFor(() => expect(lastParams(api).get('status')).toBeNull())
  })

  it('marks an inquiry as contacted and refreshes the list', async () => {
    const user = userEvent.setup()
    let current = inquiry()
    const api = mockApi({
      ...signedIn('Staff'),
      [INQUIRIES]: () => paged(current.status === 'New' ? [current] : []),
      'PUT /api/admin/inquiries/i1/status': (request) => {
        current = { ...current, status: (request.body as { status: Inquiry['status'] }).status }
        return current
      },
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'Mark contacted for Maria Santos' }))

    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/inquiries/i1/status')[0].body).toEqual({ status: 'Contacted' })
  })

  it('offers the right actions for each status', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'),
      [INQUIRIES]: () => paged([inquiry({ status: 'Contacted' }), inquiry({ id: 'i2', customerName: 'Juan Dela Cruz', status: 'Closed' })]),
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'All' }))

    expect(await screen.findByRole('button', { name: 'Close for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Juan Dela Cruz' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Close for Juan Dela Cruz' })).not.toBeInTheDocument()
  })

  it('shows an empty state and is closed to investors', async () => {
    mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([]) })
    renderApp('/admin/inquiries')
    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
  })

  it('refuses investors', async () => {
    mockApi({ ...signedIn('Investor') })
    renderApp('/admin/inquiries')
    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
