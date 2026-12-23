import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { downloadCsv } from './csv'
import { DemandVsStockReport } from './DemandVsStockReport'
import { ROUTES, demandRows } from './reportsFixtures'

vi.mock('./csv', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./csv')>()),
  downloadCsv: vi.fn(),
}))

beforeEach(() => vi.mocked(downloadCsv).mockClear())

describe('DemandVsStockReport', () => {
  it('lists inquired products that are out or low with a text badge, stock and reorder level', async () => {
    const server = mockApi({ ...signedIn('Owner'), [ROUTES.demand]: () => demandRows() })

    renderRoute(<DemandVsStockReport range={7} />)

    const table = await screen.findByRole('table', { name: 'Inquired products that are out of stock or low, 7 days' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2)
    expect(within(rows[0]).getByRole('rowheader')).toHaveTextContent('Blood Pressure Monitor')
    expect(within(rows[0]).getAllByRole('cell').map((c) => c.textContent)).toEqual(['Out of stock', '0', '3', '4', '4'])
    expect(within(rows[1]).getAllByRole('cell').map((c) => c.textContent)).toEqual(['Low stock', '4', '10', '12', '30'])
    expect(server.callsTo(ROUTES.demand)[0].url.searchParams.get('range')).toBe('7')
  })

  it('links products to their page so they can be restocked, for a user who holds products', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.demand]: () => demandRows() })

    renderRoute(<DemandVsStockReport range={30} />)

    expect(await screen.findByRole('link', { name: 'Blood Pressure Monitor' })).toHaveAttribute('href', '/admin/products/p3')
  })

  it('says so when nothing inquired about is out or low', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.demand]: () => [] })

    renderRoute(<DemandVsStockReport range={30} />)

    expect(await screen.findByText('Nothing inquired about in this period is out of stock or low.')).toBeInTheDocument()
  })

  it('exports what is on screen', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.demand]: () => demandRows() })
    const user = userEvent.setup()

    renderRoute(<DemandVsStockReport range="all" />)
    await user.click(await screen.findByRole('button', { name: 'Export CSV' }))

    const [filename, rows] = vi.mocked(downloadCsv).mock.calls[0]
    expect(filename).toBe('demand-vs-stock-all-time.csv')
    expect(rows[0]).toEqual(['Product', 'SKU', 'Status', 'Stock on hand', 'Reorder level', 'Inquiries', 'Units'])
    expect(rows[1]).toEqual(['Blood Pressure Monitor', 'BPM-1', 'Out of stock', 0, 3, 4, 4])
  })
})

describe('DemandVsStockReport sorting', () => {
  it('starts with out of stock first and sorts by the clicked column', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [ROUTES.demand]: () => demandRows() })
    renderRoute(<DemandVsStockReport range={7} />)
    const table = await screen.findByRole('table')
    const statuses = () => within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[0].textContent)
    expect(within(table).getByRole('columnheader', { name: 'Status' })).toHaveAttribute('aria-sort', 'ascending')
    expect(statuses()).toEqual(['Out of stock', 'Low stock'])

    await user.click(within(table).getByRole('button', { name: 'Units' }))
    await user.click(within(table).getByRole('button', { name: 'Units' }))
    expect(statuses()).toEqual(['Low stock', 'Out of stock'])
  })
})
