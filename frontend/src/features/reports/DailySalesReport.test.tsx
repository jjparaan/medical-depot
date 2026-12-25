import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { daysFromTodayInManila, formatDateTime, formatExpiryDate, formatMoney, todayInManila } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { pickDate } from '@/shared/test/datePicker'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { downloadCsv } from './csv'
import { ROUTES, cashCount, dailySales, reportsServer, salesDay } from './reportsFixtures'

vi.mock('./csv', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./csv')>()),
  downloadCsv: vi.fn(),
}))

beforeEach(() => vi.mocked(downloadCsv).mockClear())

const serve = (overrides: Parameters<typeof reportsServer>[0] = {}, user = signedIn('Owner')) =>
  mockApi({ ...user, ...reportsServer(overrides) })

const INTRO = 'What was sold, by day in Philippine time. Voided sales are left out of totals.'
const RANGE = '/admin/reports?report=sales&from=2026-12-22&to=2026-12-24'
const DAY = `${RANGE}&day=2026-12-24`

const cellTexts = (row: HTMLElement) => within(row).getAllByRole('cell').map((cell) => cell.textContent)
const bodyRows = (table: HTMLElement) => within(within(table).getAllByRole('rowgroup')[1]).getAllByRole('row')

describe('Daily sales tab', () => {
  it('is a fifth tab for someone who holds sales, without the period buttons or the demand sentence', async () => {
    serve()

    renderApp('/admin/reports?report=sales')

    expect(await screen.findByRole('heading', { name: 'Daily sales' })).toBeInTheDocument()
    const tabs = within(screen.getByRole('navigation', { name: 'Reports' }))
    expect(tabs.getAllByRole('link')).toHaveLength(5)
    expect(tabs.getByRole('link', { name: 'Daily sales' })).toHaveAttribute('aria-current', 'page')
    expect(screen.queryByRole('group', { name: 'Period' })).not.toBeInTheDocument()
    expect(screen.getByText(INTRO)).toBeInTheDocument()
    expect(screen.queryByText(/these figures are demand/)).not.toBeInTheDocument()
  })

  it('keeps the demand sentence on the other tabs', async () => {
    serve()

    renderApp('/admin/reports')

    expect(await screen.findByText(/these figures are demand/)).toBeInTheDocument()
    expect(screen.queryByText(INTRO)).not.toBeInTheDocument()
  })

  it('is not there without sales: the address falls back to Top products and nothing about sales is asked', async () => {
    const server = serve({}, signedIn('Investor'))

    renderApp('/admin/reports?report=sales&day=2026-12-24')

    expect(await screen.findByRole('heading', { name: 'Most inquired products' })).toBeInTheDocument()
    expect(within(screen.getByRole('navigation', { name: 'Reports' })).getAllByRole('link')).toHaveLength(4)
    expect(screen.queryByRole('link', { name: 'Daily sales' })).not.toBeInTheDocument()
    expect(server.calls.filter((call) => call.url.pathname.startsWith('/api/admin/reports/sales'))).toHaveLength(0)
  })
})

describe('Daily sales range', () => {
  it('starts on the last 7 days ending today', async () => {
    const server = serve()

    renderApp('/admin/reports?report=sales')

    await screen.findByRole('table', { name: 'Daily sales' })
    const { searchParams } = server.callsTo(ROUTES.dailySales)[0].url
    expect(searchParams.get('from')).toBe(daysFromTodayInManila(-6))
    expect(searchParams.get('to')).toBe(todayInManila())
  })

  it.each([
    ['from=2026-01-01&to=2026-06-01', 'Choose 92 days or fewer.'],
    ['from=2025-01-01&to=2025-04-03', 'Choose 92 days or fewer.'],
    ['from=2025-03-02&to=2025-03-01', 'From cannot be after To.'],
    [`from=${todayInManila()}&to=${daysFromTodayInManila(1)}`, 'To cannot be after today.'],
    ['from=2025-02-30&to=2025-03-01', 'Enter a date as yyyy-MM-dd.'],
  ])('says what is wrong with %s and loads nothing', async (query, message) => {
    const server = serve()

    renderApp(`/admin/reports?report=sales&${query}`)

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
    expect(server.callsTo(ROUTES.dailySales)).toHaveLength(0)
  })

  it('takes 92 days', async () => {
    const server = serve()

    renderApp('/admin/reports?report=sales&from=2025-01-01&to=2025-04-02')

    await screen.findByRole('table', { name: 'Daily sales' })
    expect(server.callsTo(ROUTES.dailySales)).toHaveLength(1)
  })

  it('loads the range chosen with the date pickers', async () => {
    const server = serve()
    const user = userEvent.setup()
    renderApp('/admin/reports?report=sales&from=2025-03-10&to=2025-03-20')
    await screen.findByRole('table', { name: 'Daily sales' })

    await pickDate(user, '2025-03-25', /^To/)

    await waitFor(() => expect(server.callsTo(ROUTES.dailySales)).toHaveLength(2))
    const { searchParams } = server.callsTo(ROUTES.dailySales)[1].url
    expect([searchParams.get('from'), searchParams.get('to')]).toEqual(['2025-03-10', '2025-03-25'])
    expect(screen.getByRole('link', { name: 'Daily sales' })).toHaveAttribute('aria-current', 'page')
  })

  it('shows a row per day, linked to that day, and a total row that does not sort', async () => {
    serve()
    const user = userEvent.setup()
    renderApp(RANGE)
    const table = await screen.findByRole('table', { name: 'Daily sales' })

    const rows = bodyRows(table)
    expect(rows).toHaveLength(3)
    expect(within(rows[0]).getByRole('link', { name: formatExpiryDate('2026-12-24') })).toHaveAttribute('href', DAY)
    expect(cellTexts(rows[0])).toEqual(['2', ...[1280, 12, 20, 700, 580].map(formatMoney), `Short ${formatMoney(20)}`])
    const total = () => within(table).getAllByRole('row').slice(-1)[0]
    expect(within(total()).getByRole('rowheader')).toHaveTextContent('Total')
    expect(cellTexts(total())).toEqual(['3', ...[1780, 12, 20, 1000, 780].map(formatMoney), ''])

    await user.click(within(table).getByRole('button', { name: 'Revenue' }))

    expect(bodyRows(table).map((row) => cellTexts(row)[1])).toEqual([0, 500, 1280].map(formatMoney))
    expect(within(total()).getByRole('rowheader')).toHaveTextContent('Total')
  })

  it('shows each day\'s cash count, up to date, and says in words when sales changed after it', async () => {
    serve()
    renderApp(RANGE)
    const rows = bodyRows(await screen.findByRole('table', { name: 'Daily sales' }))
    const cashCells = () => rows.map((row) => cellTexts(row)[6])

    expect(cashCells()).toEqual([`Short ${formatMoney(20)}`, 'Not counted', `Over ${formatMoney(50)}Sales changed after this count`])
    expect(within(rows[1]).getByText('Not counted')).toHaveClass('muted')
    expect(within(rows[2]).getByText('Sales changed after this count')).toHaveClass('muted')
  })

  it('sorts by the cash difference, with uncounted days last either way', async () => {
    serve()
    const user = userEvent.setup()
    renderApp(RANGE)
    const table = await screen.findByRole('table', { name: 'Daily sales' })
    const dates = () => bodyRows(table).map((row) => within(row).getByRole('rowheader').textContent)
    const [short, uncounted, over] = ['2026-12-24', '2026-12-23', '2026-12-22'].map(formatExpiryDate)

    await user.click(within(table).getByRole('button', { name: 'Cash count' }))
    expect(dates()).toEqual([short, over, uncounted])

    await user.click(within(table).getByRole('button', { name: 'Cash count' }))
    expect(dates()).toEqual([over, short, uncounted])
  })

  it('lists the payments of the range under the table', async () => {
    serve()
    renderApp(RANGE)

    const table = await screen.findByRole('table', { name: 'Payments' })

    const rows = bodyRows(table)
    expect(rows.map((row) => within(row).getByRole('rowheader').textContent)).toEqual(['Cash', 'Bank transfer', 'Not recorded'])
    expect(cellTexts(rows[1])).toEqual(['1', formatMoney(1200)])
    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent).slice(-2)).toEqual(['Daily sales', 'Payments'])
  })

  it('says so when the range has no payments', async () => {
    serve({ [ROUTES.dailySales]: () => ({ ...dailySales(), payments: [] }) })

    renderApp(RANGE)

    expect(await screen.findByText('No sales in these dates.')).toBeInTheDocument()
    expect(screen.queryByRole('table', { name: 'Payments' })).not.toBeInTheDocument()
  })

  it('exports the day rows and the total', async () => {
    serve()
    const user = userEvent.setup()
    renderApp(RANGE)

    await user.click(await screen.findByRole('button', { name: 'Export CSV' }))

    expect(downloadCsv).toHaveBeenCalledExactlyOnceWith('daily-sales-2026-12-22-to-2026-12-24.csv', [
      ['Date', 'Sales', 'Revenue', 'VAT removed', 'Discount', 'Cost', 'Profit', 'Cash difference'],
      ['2026-12-24', 2, 1280, 12, 20, 700, 580, -20],
      ['2026-12-23', 0, 0, 0, 0, 0, 0, ''],
      ['2026-12-22', 1, 500, 0, 0, 300, 200, 50],
      ['Total', 3, 1780, 12, 20, 1000, 780, ''],
    ])
  })

  it('says when it could not load, and Retry tries again', async () => {
    let calls = 0
    serve({ [ROUTES.dailySales]: () => (++calls === 1 ? jsonResponse(500, { title: 'boom' }) : dailySales()) })
    const user = userEvent.setup()
    renderApp(RANGE)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this report.')
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await screen.findByRole('table', { name: 'Daily sales' })).toBeInTheDocument()
  })
})

describe('Daily sales range refetch', () => {
  afterEach(() => vi.useRealTimers())

  it('says once, with one Retry, when reading the range again fails', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-25T01:00:00Z'))
    let calls = 0
    serve({ [ROUTES.dailySales]: () => (++calls === 1 ? dailySales() : jsonResponse(500, { title: 'boom' })) })
    const user = userEvent.setup()
    renderApp(RANGE)
    await user.click(await screen.findByRole('link', { name: formatExpiryDate('2026-12-24') }))
    await screen.findByRole('region', { name: 'Totals' })

    // Old enough to be read again on the way back.
    vi.setSystemTime(new Date('2026-12-25T01:05:00Z'))
    await user.click(screen.getByRole('link', { name: 'Back to all days' }))

    await screen.findByText('Could not load this report.')
    expect(calls).toBe(2)
    expect(screen.getAllByRole('alert')).toHaveLength(1)
    expect(screen.getAllByRole('button', { name: 'Retry' })).toHaveLength(1)
  })
})

describe('Daily sales day', () => {
  it('opens from the range and goes back to the same one', async () => {
    const server = serve()
    const user = userEvent.setup()
    renderApp(RANGE)

    await user.click(await screen.findByRole('link', { name: formatExpiryDate('2026-12-24') }))
    expect(await screen.findByRole('region', { name: 'Totals' })).toBeInTheDocument()
    expect(server.callsTo(ROUTES.salesDay)).toHaveLength(1)
    await user.click(screen.getByRole('link', { name: 'Back to all days' }))

    expect(await screen.findByRole('link', { name: formatExpiryDate('2026-12-24') })).toHaveAttribute('href', DAY)
  })

  it('shows the totals, every sale, the items and the discounts', async () => {
    serve()

    renderApp(DAY)

    const totals = await screen.findByRole('region', { name: 'Totals' })
    expect(screen.getByRole('heading', { name: formatExpiryDate('2026-12-24') })).toBeInTheDocument()
    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent).slice(1)).toEqual([
      'Totals', 'Sales', 'Items sold', 'Discounts and VAT', 'Payments', 'Cash count',
    ])
    for (const [label, value] of [
      ['Sales', '2'],
      ['Revenue', formatMoney(1280)],
      ['VAT removed', formatMoney(12)],
      ['Discount', formatMoney(20)],
      ['Cost', formatMoney(700)],
      ['Profit', formatMoney(580)],
    ]) {
      expect(within(totals).getByRole('region', { name: label })).toHaveTextContent(value)
    }

    const sales = bodyRows(screen.getByRole('table', { name: 'Sales' }))
    expect(sales).toHaveLength(3)
    expect(within(sales[0]).getByRole('link', { name: formatDateTime('2026-12-24T01:15:00Z') })).toHaveAttribute('href', '/admin/sales/s1')
    expect(cellTexts(sales[0])).toEqual(['Ana Reyes', 'Inquiry', 'Senior citizen', formatMoney(80), 'Olive Owner', 'Cash'])
    expect(cellTexts(sales[1])[5]).toBe('Not recorded')
    expect(screen.queryByText('GC-778')).not.toBeInTheDocument()
    expect(within(sales[1]).getByText('Voided')).toHaveClass('badge')
    expect(cellTexts(sales[1])[0]).toContain('Walk-in customer')
    expect(within(sales[0]).queryByText('Voided')).not.toBeInTheDocument()

    const items = bodyRows(screen.getByRole('table', { name: 'Items sold' }))
    expect(within(items[0]).getByRole('rowheader')).toHaveTextContent('Blood Pressure Monitor')
    expect(cellTexts(items[0])).toEqual(['1', ...[1200, 650, 550].map(formatMoney)])

    const discounts = bodyRows(screen.getByRole('table', { name: 'Discounts and VAT' }))
    expect(discounts.map((row) => within(row).getByRole('rowheader').textContent)).toEqual(['Senior citizen', 'PWD'])
    expect(cellTexts(discounts[0])).toEqual(['1', formatMoney(12), formatMoney(20)])
  })

  it('shows the payments of the day, and that it was not counted', async () => {
    serve()

    renderApp(DAY)

    const rows = bodyRows(await screen.findByRole('table', { name: 'Payments' }))
    expect(rows.map((row) => within(row).getByRole('rowheader').textContent)).toEqual(['Cash', 'GCash'])
    expect(cellTexts(rows[1])).toEqual(['1', formatMoney(1200)])
    expect(within(screen.getByRole('region', { name: 'Cash count' })).getByText('Not counted.')).toBeInTheDocument()
  })

  it('shows the saved count of the day, and says when sales changed after it', async () => {
    serve({ [ROUTES.salesDay]: () => ({ ...salesDay(), cashCount: cashCount({ salesChanged: true, differenceNow: 0 }) }) })

    renderApp(DAY)

    const count = await screen.findByRole('region', { name: 'Cash count' })
    expect(within(count).getByText(`Short by ${formatMoney(20)}`)).toBeInTheDocument()
    expect(within(count).getByText('Sales changed after this count. The count now matches.')).toBeInTheDocument()
    expect(within(count).queryByText('Not counted.')).not.toBeInTheDocument()
  })

  it('shows the count of a day without sales', async () => {
    serve({ [ROUTES.salesDay]: () => ({ ...salesDay(), sales: [], items: [], payments: [], cashCount: cashCount() }) })

    renderApp(DAY)

    const count = await screen.findByRole('region', { name: 'Cash count' })
    expect(within(count).getByText(`Short by ${formatMoney(20)}`)).toBeInTheDocument()
    expect(screen.getByText('No sales on this day.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Print / Save as PDF' })).toBeInTheDocument()
  })

  it('shows the time as plain text to someone who cannot open sales', async () => {
    serve({}, signedIn('Owner', 'No Till', ['reports', 'sales']))

    renderApp(DAY)

    const table = await screen.findByRole('table', { name: 'Sales' })
    expect(within(table).getByText(formatDateTime('2026-12-24T01:15:00Z'))).toBeInTheDocument()
    expect(within(table).queryByRole('link')).not.toBeInTheDocument()
  })

  it('exports every sale with its status, and the items', async () => {
    serve()
    const user = userEvent.setup()
    renderApp(DAY)

    await user.click(await screen.findByRole('button', { name: 'Export sales CSV' }))
    await user.click(screen.getByRole('button', { name: 'Export items CSV' }))
    await user.click(screen.getByRole('button', { name: 'Export payments CSV' }))

    expect(vi.mocked(downloadCsv).mock.calls).toEqual([
      [
        'sales-2026-12-24.csv',
        [
          ['Time', 'Customer', 'Source', 'Discount', 'Status', 'Total', 'Sold by', 'Paid by', 'Reference'],
          [formatDateTime('2026-12-24T01:15:00Z'), 'Ana Reyes', 'Inquiry', 'Senior citizen', 'Completed', 80, 'Olive Owner', 'Cash', ''],
          [formatDateTime('2026-12-24T03:30:00Z'), 'Walk-in customer', 'Walk-in', '', 'Voided', 999, 'Sam Staff', 'Not recorded', ''],
          [formatDateTime('2026-12-24T06:45:00Z'), 'Ben Cruz', 'Phone', '', 'Completed', 1200, 'Sam Staff', 'GCash', 'GC-778'],
        ],
      ],
      [
        'items-2026-12-24.csv',
        [
          ['Product', 'Quantity', 'Revenue', 'Cost', 'Profit'],
          ['Blood Pressure Monitor', 1, 1200, 650, 550],
          ['Paracetamol 500mg', 4, 80, 50, 30],
        ],
      ],
      [
        'payments-2026-12-24.csv',
        [
          ['Paid by', 'Sales', 'Total'],
          ['Cash', 1, 80],
          ['GCash', 1, 1200],
        ],
      ],
    ])
  })

  it('says so for a day with no sales', async () => {
    serve({ [ROUTES.salesDay]: () => ({ ...salesDay(), sales: [], items: [], payments: [] }) })

    renderApp(DAY)

    expect(await screen.findByText('No sales on this day.')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Cash count' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Export/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to all days' })).toBeInTheDocument()
  })

  it('says when it could not load, and Retry tries again', async () => {
    let calls = 0
    serve({ [ROUTES.salesDay]: () => (++calls === 1 ? jsonResponse(500, { title: 'boom' }) : salesDay()) })
    const user = userEvent.setup()
    renderApp(DAY)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this report.')
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await screen.findByRole('region', { name: 'Totals' })).toBeInTheDocument()
  })

  it('shows the range when the day in the address is not a date', async () => {
    serve()

    renderApp(`${RANGE}&day=nonsense`)

    expect(await screen.findByRole('table', { name: 'Daily sales' })).toBeInTheDocument()
  })
})

describe('Daily sales printing', () => {
  const header = () => document.querySelector<HTMLElement>('.daily-report .print-only')!

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it.each([
    ['range', RANGE, `${formatExpiryDate('2026-12-22')} to ${formatExpiryDate('2026-12-24')}`],
    ['day', DAY, formatExpiryDate('2026-12-24')],
  ])('prints the %s view, headed by the store, the title, the dates with their year and when', async (_, address, dates) => {
    const print = vi.fn()
    vi.stubGlobal('print', print)
    serve()
    const user = userEvent.setup()
    renderApp(address)

    await user.click(await screen.findByRole('button', { name: 'Print / Save as PDF' }))

    expect(print).toHaveBeenCalledOnce()
    await waitFor(() => expect(header()).toHaveTextContent('Botica Uno'))
    expect(header()).toHaveTextContent('Daily sales')
    expect(header()).toHaveTextContent(dates)
    expect(header()).toHaveTextContent('Printed ')
  })

  it('dates the printout when it is printed, not when the page was opened', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-25T01:00:00Z'))
    serve()
    renderApp(RANGE)
    await screen.findByRole('button', { name: 'Print / Save as PDF' })

    vi.setSystemTime(new Date('2026-12-25T05:30:00Z'))
    act(() => void window.dispatchEvent(new Event('beforeprint')))

    expect(header()).toHaveTextContent(`Printed ${formatDateTime('2026-12-25T05:30:00Z')}`)
  })

  it.each([
    ['is empty', () => ({ storeName: '', storeAddress: '', storeTin: '', vatRegistered: null })],
    ['cannot be read', () => jsonResponse(500, { title: 'boom' })],
  ])('leaves the store name out when it %s', async (_, answer) => {
    const server = serve({ [ROUTES.storeInfo]: answer })
    renderApp(RANGE)
    await screen.findByRole('table', { name: 'Daily sales' })
    await waitFor(() => expect(server.callsTo(ROUTES.storeInfo)).toHaveLength(1))

    expect(header().firstElementChild).toHaveTextContent('Daily sales')
  })

  it('says a day after today has not happened, and asks nothing', async () => {
    const server = serve()

    renderApp(`${RANGE}&day=${daysFromTodayInManila(1)}`)

    expect(await screen.findByText('That day has not happened yet.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to all days' })).toHaveAttribute('href', RANGE)
    expect(screen.queryByRole('button', { name: /Retry|Print/ })).not.toBeInTheDocument()
    expect(server.calls.filter((call) => call.url.pathname.startsWith('/api/admin/reports/sales'))).toHaveLength(0)
  })
})
