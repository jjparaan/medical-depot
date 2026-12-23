import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useAuth } from '@/features/auth'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { downloadCsv } from './csv'
import { ROUTES, topRows } from './reportsFixtures'
import { TopInquiredReport } from './TopInquiredReport'

vi.mock('./csv', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./csv')>()),
  downloadCsv: vi.fn(),
}))

beforeEach(() => vi.mocked(downloadCsv).mockClear())

/** Shows the signed-in user's name once /auth/me has resolved, so a test can tell "not loaded yet" from "loaded without the permission". */
function AuthProbe() {
  const { user } = useAuth()
  return <p>{user ? `Signed in as ${user.fullName}` : null}</p>
}

describe('TopInquiredReport', () => {
  it('ranks the products with their inquiries, units and the change from the previous period', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.top]: () => topRows() })

    renderRoute(<TopInquiredReport range={30} />)

    const table = await screen.findByRole('table', { name: 'Most inquired products, 30 days' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(4)
    // The product name is the row header; the other columns are cells.
    expect(within(rows[0]).getByRole('rowheader')).toHaveTextContent('Paracetamol 500mg')
    const cells = within(rows[0]).getAllByRole('cell')
    expect(cells.slice(0, 3).map((c) => c.textContent)).toEqual(['1', '12', '30'])
    expect(within(rows[0]).getByText('Up from 8')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Down from 12')).toBeInTheDocument()
    expect(within(rows[2]).getByText('New')).toBeInTheDocument()
    expect(within(rows[3]).getByText('Same as before (3)')).toBeInTheDocument()
  })

  it('asks the server for the chosen range and shows no comparison for all time', async () => {
    const server = mockApi({
      ...signedIn('Owner'),
      [ROUTES.top]: () => topRows().map((row) => ({ ...row, previousInquiries: null })),
    })

    renderRoute(<TopInquiredReport range="all" />)

    expect(await screen.findByRole('table', { name: 'Most inquired products, All time' })).toBeInTheDocument()
    expect(server.callsTo(ROUTES.top)[0].url.searchParams.get('range')).toBe('all')
    expect(screen.getAllByText('—')).toHaveLength(4)
  })

  it('links each product for a user who holds products, and shows plain names to one who does not', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.top]: () => topRows() })
    const first = renderRoute(<TopInquiredReport range={30} />)

    expect(await screen.findByRole('link', { name: 'Paracetamol 500mg' })).toHaveAttribute('href', '/admin/products/p1')
    first.unmount()

    mockApi({ ...signedIn('Investor'), [ROUTES.top]: () => topRows() })
    renderRoute(
      <>
        <AuthProbe />
        <TopInquiredReport range={30} />
      </>,
    )

    // Wait until the user is known: only then does "no link" mean the permission is missing, not that sign-in is still loading.
    expect(await screen.findByText('Signed in as Test Investor')).toBeInTheDocument()
    expect(await screen.findByText('Paracetamol 500mg')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Paracetamol 500mg' })).not.toBeInTheDocument()
  })

  it('says so when there were no inquiries', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.top]: () => [] })

    renderRoute(<TopInquiredReport range={7} />)

    expect(await screen.findByText('No inquiries in this period.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument()
  })

  it('shows an error with Retry that tries again', async () => {
    let calls = 0
    mockApi({
      ...signedIn('Owner'),
      [ROUTES.top]: () => (++calls === 1 ? jsonResponse(500, { title: 'boom' }) : topRows()),
    })
    const user = userEvent.setup()

    renderRoute(<TopInquiredReport range={30} />)
    await screen.findByRole('alert')
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await screen.findByRole('table', { name: 'Most inquired products, 30 days' })).toBeInTheDocument()
  })

  it('exports exactly what is on screen', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.top]: () => topRows() })
    const user = userEvent.setup()

    renderRoute(<TopInquiredReport range={30} />)
    await user.click(await screen.findByRole('button', { name: 'Export CSV' }))

    expect(downloadCsv).toHaveBeenCalledTimes(1)
    const [filename, rows] = vi.mocked(downloadCsv).mock.calls[0]
    expect(filename).toBe('most-inquired-30-days.csv')
    expect(rows[0]).toEqual(['Rank', 'Product', 'Inquiries', 'Units', 'Inquiries in the previous period'])
    expect(rows[1]).toEqual([1, 'Paracetamol 500mg', 12, 30, 8])
    expect(rows).toHaveLength(5)
  })
})

describe('TopInquiredReport sorting', () => {
  it('sorts by the clicked column while each product keeps its rank', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [ROUTES.top]: () => topRows() })
    renderRoute(<TopInquiredReport range={30} />)
    const table = await screen.findByRole('table', { name: 'Most inquired products, 30 days' })
    const ranks = () => within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[0].textContent)
    expect(ranks()).toEqual(['1', '2', '3', '4'])

    await user.click(within(table).getByRole('button', { name: 'Rank' }))
    expect(ranks()).toEqual(['4', '3', '2', '1'])

    await user.click(within(table).getByRole('button', { name: 'Product' }))
    const names = within(table).getAllByRole('rowheader').map((cell) => cell.textContent!)
    expect(names).toEqual([...names].sort((a, b) => a.localeCompare(b)))
  })
})
