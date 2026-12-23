import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { orderSummary } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const LIST = 'GET /api/admin/purchase-orders'
const paged = (items: ReturnType<typeof orderSummary>[], total = items.length, page = 1) => ({ items, total, page, pageSize: 20 })

const lastQuery = (api: ReturnType<typeof mockApi>) => {
  const calls = api.callsTo(LIST)
  return calls[calls.length - 1].url.searchParams
}

describe('OrdersPage', () => {
  it('shows a loading line, then each order with number, supplier, status, expected date and total', async () => {
    mockApi({
      ...signedIn('Staff'),
      [LIST]: () =>
        paged([
          orderSummary({ expectedOn: '2026-12-28', status: 'PartlyReceived', total: 1250.5 }),
          orderSummary({ id: 'o2', number: 'PO-0002', status: 'Received', closedShort: true }),
          orderSummary({ id: 'o3', number: 'PO-0003', status: 'Received' }),
        ]),
    })

    renderApp('/admin/purchasing')

    expect(await screen.findByText('Loading orders…')).toBeInTheDocument()
    const list = await screen.findByRole('list', { name: 'Purchase orders' })
    const [first, second, third] = within(list).getAllByRole('listitem')
    expect(within(first).getByRole('link', { name: 'PO-0001' })).toHaveAttribute('href', '/admin/purchasing/orders/o1')
    expect(first).toHaveTextContent('Acme Medical Supply')
    expect(first).toHaveTextContent('Partly received')
    expect(first).toHaveTextContent('Expected Dec 28, 2026')
    expect(first).toHaveTextContent('₱1,250.50')
    expect(second).toHaveTextContent('Received (short)')
    expect(within(third).getByText('Received')).toBeInTheDocument()
    expect(third).not.toHaveTextContent('Expected')
    expect(screen.getByRole('link', { name: 'New order' })).toHaveAttribute('href', '/admin/purchasing/orders/new')
  })

  it('says when there are none', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => paged([]) })

    renderApp('/admin/purchasing')

    expect(await screen.findByText('No purchase orders found.')).toBeInTheDocument()
  })

  it('says when they cannot be loaded', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => jsonResponse(500, {}) })

    renderApp('/admin/purchasing')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load purchase orders. Please try again.')
  })

  it('sends the status chip and the search in the request', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([orderSummary()]) })
    renderApp('/admin/purchasing')
    const chips = await screen.findByRole('group', { name: 'Filter by status' })
    expect(within(chips).getAllByRole('button').map((b) => b.textContent)).toEqual([
      'All', 'Draft', 'Ordered', 'Partly received', 'Received', 'Cancelled',
    ])
    expect(within(chips).getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true')
    await screen.findByRole('list', { name: 'Purchase orders' })
    expect(api.callsTo(LIST)[0].url.searchParams.has('status')).toBe(false)

    await user.click(within(chips).getByRole('button', { name: 'Partly received' }))
    await waitFor(() => expect(lastQuery(api).get('status')).toBe('PartlyReceived'))
    expect(within(chips).getByRole('button', { name: 'Partly received' })).toHaveAttribute('aria-pressed', 'true')

    await user.type(screen.getByLabelText('Search orders'), ' PO-0007 ')
    await waitFor(() => expect(lastQuery(api).get('search')).toBe('PO-0007'))
    expect(lastQuery(api).get('status')).toBe('PartlyReceived')
  })

  it('pages, and returns to page 1 when a filter changes', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([orderSummary()], 45) })
    renderApp('/admin/purchasing')

    await user.click(await screen.findByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastQuery(api).get('page')).toBe('2'))

    await user.click(screen.getByRole('button', { name: 'Draft' }))
    await waitFor(() => expect(lastQuery(api).get('status')).toBe('Draft'))
    expect(lastQuery(api).get('page')).toBe('1')
  })

  it('has the Orders tab current and a Purchasing menu link', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => paged([]) })

    renderApp('/admin/purchasing')

    const tabs = await screen.findByRole('navigation', { name: 'Purchasing' })
    expect(within(tabs).getByRole('link', { name: 'Orders' })).toHaveAttribute('aria-current', 'page')
    expect(within(tabs).getByRole('link', { name: 'Suppliers' })).toHaveAttribute('href', '/admin/purchasing/suppliers')
    expect(within(screen.getByRole('navigation', { name: 'Admin' })).getByRole('link', { name: 'Purchasing' })).toBeInTheDocument()
  })

  it.each(['/admin/purchasing', '/admin/purchasing/orders/new', '/admin/purchasing/orders/o1', '/admin/purchasing/orders/o1/edit'])(
    'closes %s to a role without purchasing',
    async (url) => {
      const api = mockApi({ ...signedIn('Investor') })

      renderApp(url)

      expect(await screen.findByRole('heading', { name: /access|allowed|forbidden|permission/i })).toBeInTheDocument()
      expect(within(screen.getByRole('navigation', { name: 'Admin' })).queryByRole('link', { name: 'Purchasing' })).not.toBeInTheDocument()
      expect(api.calls.filter((c) => c.url.pathname.startsWith('/api/admin'))).toHaveLength(0)
    },
  )
})

describe('OrdersPage sorting', () => {
  it('asks the server for the chosen order and goes back to page 1; newest first sends nothing', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([orderSummary()], 45) })
    renderApp('/admin/purchasing')
    await user.click(await screen.findByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastQuery(api).get('page')).toBe('2'))
    expect(lastQuery(api).has('sort')).toBe(false)
    expect(screen.getByLabelText('Sort by')).toHaveDisplayValue('Date created, descending')

    await user.selectOptions(screen.getByLabelText('Sort by'), 'Supplier, ascending')

    await waitFor(() => expect(lastQuery(api).get('sort')).toBe('supplier'))
    expect(lastQuery(api).get('dir')).toBe('asc')
    expect(lastQuery(api).get('page')).toBe('1')
  })
})
