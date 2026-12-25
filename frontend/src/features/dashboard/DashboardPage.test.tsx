import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import userEvent from '@testing-library/user-event'
import { waitFor } from '@testing-library/react'
import type { DashboardSummary, ExpiryListItem } from './types'
import type { SalesSummary } from '@/features/sales'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const SUMMARY = 'GET /api/admin/dashboard/summary'
const SALES = 'GET /api/admin/sales/summary'

const salesSummary = (): SalesSummary => ({
  period: 'month',
  from: null,
  revenue: 5000,
  cost: 3000,
  profit: 2000,
  margin: 0.4,
  salesCount: 7,
})

const summary = (overrides: Partial<DashboardSummary> = {}): DashboardSummary => ({
  totalProducts: 12,
  publishedProducts: 11,
  unitsOnHand: 15,
  inventoryCostValue: 200,
  inventoryRetailValue: 300,
  lowStockCount: 2,
  outOfStockCount: 1,
  openInquiries: 4,
  followUpsDue: 3,
  lowStock: [
    { productId: 'pc', sku: 'C', name: 'Product C', stockOnHand: 0, reorderLevel: 2 },
    { productId: 'pb', sku: 'B', name: 'Product B', stockOnHand: 5, reorderLevel: 5 },
  ],
  expiredBatches: 0,
  expiredUnits: 0,
  expiringSoonBatches: 0,
  expiringSoonUnits: 0,
  expiryList: [],
  ...overrides,
})

const expiryItems = (): ExpiryListItem[] => [
  {
    productId: 'pa',
    productName: 'Paracetamol 500mg',
    sku: 'PARA',
    batchId: 'b1',
    lotNumber: 'L1',
    expiryDate: '2026-12-17',
    quantity: 4,
    daysLeft: -2,
  },
  {
    productId: 'pa',
    productName: 'Paracetamol 500mg',
    sku: 'PARA',
    batchId: 'b2',
    lotNumber: 'L2',
    expiryDate: '2026-12-19',
    quantity: 3,
    daysLeft: 0,
  },
  {
    productId: 'pb',
    productName: 'Product B',
    sku: 'B',
    batchId: 'b3',
    lotNumber: 'L3',
    expiryDate: '2027-01-10',
    quantity: 2,
    daysLeft: 5,
  },
  {
    productId: 'pc',
    productName: 'Product C',
    sku: 'C',
    batchId: 'b4',
    lotNumber: 'L4',
    expiryDate: '2027-01-06',
    quantity: 1,
    daysLeft: 1,
  },
]

const flagged = () =>
  summary({ expiredBatches: 2, expiredUnits: 9, expiringSoonBatches: 1, expiringSoonUnits: 3, expiryList: expiryItems() })
const MOVEMENTS = 'POST /api/admin/products/pa/stock-movements'

const stat = (label: string) => within(screen.getByRole('region', { name: label }))

describe('DashboardPage', () => {
  it('shows the key figures', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Units on hand' })).toBeInTheDocument()
    expect(stat('Products').getByText('12')).toBeInTheDocument()
    expect(stat('Products').getByText('11 published')).toBeInTheDocument()
    expect(stat('Units on hand').getByText('15')).toBeInTheDocument()
    expect(stat('Inventory value (cost)').getByText(/200\.00/)).toBeInTheDocument()
    expect(stat('Inventory value (retail)').getByText(/300\.00/)).toBeInTheDocument()
    expect(stat('Low stock').getByText('2')).toBeInTheDocument()
    expect(stat('Out of stock').getByText('1')).toBeInTheDocument()
    expect(stat('Open inquiries').getByText('4')).toBeInTheDocument()
    expect(stat('Follow-ups due').getByText('3')).toBeInTheDocument()
  })

  it('lists low stock items and links them to the product page for the owner', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByRole('link', { name: 'Product C' })).toHaveAttribute('href', '/admin/products/pc')
    expect(within(list).getByText(/0 on hand/)).toBeInTheDocument()
    expect(within(list).getByText(/reorder at 5/)).toBeInTheDocument()
  })

  it('shows investors the same figures without product links', async () => {
    mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByText('Product C')).toBeInTheDocument()
    expect(within(list).queryByRole('link')).not.toBeInTheDocument()
  })

  it('shows the sales cards to the owner', async () => {
    const api = mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Revenue' })).toBeInTheDocument()
    expect(stat('Profit').getByText('40% margin')).toBeInTheDocument()
    expect(stat('Sales').getByText('7')).toBeInTheDocument()
    expect(api.callsTo(SALES)).toHaveLength(1)
  })

  it('keeps the other figures and shows an alert in the sales section when the sales summary fails', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: () => jsonResponse(500, {}) })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Units on hand' })).toBeInTheDocument()
    expect(stat('Units on hand').getByText('15')).toBeInTheDocument()
    expect(stat('Open inquiries').getByText('4')).toBeInTheDocument()
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load sales figures.')
    expect(screen.getByRole('group', { name: 'Sales period' })).toBeInTheDocument()
  })

  it('does not show the sales cards to an investor', async () => {
    const api = mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Open inquiries' })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Revenue' })).not.toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Sales period' })).not.toBeInTheDocument()
    expect(api.callsTo(SALES)).toHaveLength(0)
  })

  it('links the follow-ups card to the due inquiries for someone who can open inquiries', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    const card = await screen.findByRole('region', { name: 'Follow-ups due' })
    expect(within(card).getByRole('link', { name: 'View' })).toHaveAttribute('href', '/admin/inquiries?followUp=due')
    expect(stat('Open inquiries').queryByRole('link')).not.toBeInTheDocument()
  })

  it('shows the follow-ups card without a link when nothing is due', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary({ followUpsDue: 0 }), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Follow-ups due' })).toBeInTheDocument()
    expect(stat('Follow-ups due').getByText('0')).toBeInTheDocument()
    expect(stat('Follow-ups due').queryByRole('link')).not.toBeInTheDocument()
  })

  it('shows an investor the follow-ups card without a link', async () => {
    mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Follow-ups due' })).toBeInTheDocument()
    expect(stat('Follow-ups due').getByText('3')).toBeInTheDocument()
    expect(stat('Follow-ups due').queryByRole('link')).not.toBeInTheDocument()
  })

  it('shows the expired and expiring-soon cards', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => flagged(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Expired' })).toBeInTheDocument()
    expect(stat('Expired').getByText('2 batches')).toBeInTheDocument()
    expect(stat('Expired').getByText('9 units')).toBeInTheDocument()
    expect(stat('Expiring soon').getByText('1 batch')).toBeInTheDocument()
    expect(stat('Expiring soon').getByText('3 units')).toBeInTheDocument()
  })

  it('lists the flagged lots with their dates, quantities and how long is left', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => flagged(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('heading', { name: 'Expiring and expired stock' })).toBeInTheDocument()
    const list = screen.getByRole('list', { name: 'Expiring stock' })
    const rows = within(list).getAllByRole('listitem')
    expect(rows).toHaveLength(4)
    expect(within(rows[0]).getByRole('link', { name: 'Paracetamol 500mg' })).toHaveAttribute('href', '/admin/products/pa')
    expect(within(rows[0]).getByText(/Lot L1/)).toHaveTextContent('Lot L1 · Dec 17, 2026 · 4 units')
    expect(within(rows[0]).getByText('Expired')).toBeInTheDocument()
    expect(within(rows[0]).getByText('expired 2 days ago')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Expiring soon')).toBeInTheDocument()
    expect(within(rows[1]).getByText('expires today')).toBeInTheDocument()
    expect(within(rows[2]).getByText('5 days left')).toBeInTheDocument()
    expect(within(rows[3]).getByText('1 day left')).toBeInTheDocument()
  })

  it('says when no stock is expiring soon', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByText('No stock is expiring soon.')).toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Expiring stock' })).not.toBeInTheDocument()
  })

  it('offers Write off on expired lots only, and asks before doing it', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => flagged(), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Expiring stock' })
    expect(within(list).getAllByRole('button', { name: /Write off/ })).toHaveLength(1)
    await user.click(within(list).getByRole('button', { name: 'Write off lot L1 of Paracetamol 500mg' }))

    const dialog = screen.getByRole('dialog', { name: 'Write off lot L1 of Paracetamol 500mg?' })
    expect(dialog).toHaveTextContent('This takes 4 units out of stock as expired.')
    expect(within(dialog).getByRole('button', { name: 'Write off 4 units' })).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Write off lot L1 of Paracetamol 500mg' })).toHaveFocus()
  })

  it('writes the lot off and refreshes the dashboard', async () => {
    const user = userEvent.setup()
    let written = false
    const api = mockApi({
      ...signedIn('Owner'),
      [SUMMARY]: () => (written ? summary() : flagged()),
      [SALES]: salesSummary,
      [MOVEMENTS]: () => {
        written = true
        return { id: 'm1' }
      },
    })

    renderApp('/admin/dashboard')

    await user.click(await screen.findByRole('button', { name: 'Write off lot L1 of Paracetamol 500mg' }))
    await user.click(screen.getByRole('button', { name: 'Write off 4 units' }))

    await waitFor(() => expect(api.callsTo(MOVEMENTS)).toHaveLength(1))
    expect(await screen.findByText(/^Lot .+ written off\.$/)).toBeInTheDocument()
    expect(api.callsTo(MOVEMENTS)[0].body).toEqual({
      quantityChange: -4,
      reason: 'Expired',
      note: 'Written off: expired lot L1',
      batchId: 'b1',
    })
    expect(await screen.findByText('No stock is expiring soon.')).toBeInTheDocument()
    expect(api.callsTo(SUMMARY).length).toBeGreaterThanOrEqual(2)
  })

  it('keeps the dialog open with the server message when the write-off fails', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [SUMMARY]: () => flagged(),
      [SALES]: salesSummary,
      [MOVEMENTS]: () => jsonResponse(400, { title: 'Validation failed', errors: { quantityChange: ['That lot has only 2 units left.'] } }),
    })

    renderApp('/admin/dashboard')

    await user.click(await screen.findByRole('button', { name: 'Write off lot L1 of Paracetamol 500mg' }))
    await user.click(screen.getByRole('button', { name: 'Write off 4 units' }))

    const dialog = screen.getByRole('dialog')
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('That lot has only 2 units left.')

    // Cancelling clears the message, so the next try starts clean.
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    await user.click(screen.getByRole('button', { name: 'Write off lot L1 of Paracetamol 500mg' }))
    expect(within(screen.getByRole('dialog')).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows an investor the expiry cards and rows without Write off or product links', async () => {
    mockApi({ ...signedIn('Investor'), [SUMMARY]: () => flagged() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Expiring stock' })
    expect(stat('Expired').getByText('2 batches')).toBeInTheDocument()
    expect(within(list).getAllByText('Paracetamol 500mg')).toHaveLength(2)
    expect(within(list).getAllByText('expired 2 days ago')).toHaveLength(1)
    expect(within(list).queryByRole('button')).not.toBeInTheDocument()
    expect(within(list).queryByRole('link')).not.toBeInTheDocument()
  })

  it('says when nothing needs restocking', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary({ lowStockCount: 0, lowStock: [] }), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByText('Nothing needs restocking.')).toBeInTheDocument()
  })

  it('shows an error when the summary cannot be loaded', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => jsonResponse(500, {}), [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the dashboard')
  })

  it('keeps its title while loading and when loading fails', async () => {
    let answer: (response: unknown) => void = () => {}
    const pending = new Promise((resolve) => (answer = resolve))
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => pending, [SALES]: salesSummary })

    renderApp('/admin/dashboard')

    expect(await screen.findByText('Loading dashboard…')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()

    answer(jsonResponse(500, {}))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the dashboard')
    expect(screen.getByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
