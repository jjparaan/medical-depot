import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { formatDateTime } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { saleSummary } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { stubPhone } from '@/shared/test/screenWidth'
import type { SaleSummary } from './types'

const LIST = 'GET /api/admin/sales'
const paged = (items: SaleSummary[], total = items.length) => ({ items, total, page: 1, pageSize: 20 })
const rows = async () => within(await screen.findByRole('table', { name: 'Sales' })).getAllByRole('row').slice(1)

afterEach(() => vi.unstubAllGlobals())

describe('SalesPage', () => {
  it('lists sales with time, customer, source, total, seller and a Voided badge', async () => {
    mockApi({
      ...signedIn('Owner'),
      [LIST]: () =>
        paged([
          saleSummary(),
          saleSummary({ id: 's2', source: 'Inquiry', inquiryId: 'i1', customerName: 'Maria Santos', status: 'Voided', total: 1200 }),
        ]),
    })

    renderApp('/admin/sales')

    const [walkIn, fromInquiry] = await rows()
    expect(within(walkIn).getByRole('link', { name: formatDateTime('2026-12-23T02:00:00Z') })).toHaveAttribute('href', '/admin/sales/s1')
    expect(walkIn).toHaveTextContent('Walk-in customer')
    expect(within(walkIn).getByText('Walk-in')).toBeInTheDocument()
    expect(walkIn).toHaveTextContent('₱150.00')
    expect(walkIn).toHaveTextContent('Test Staff')
    expect(within(walkIn).queryByText('Voided')).not.toBeInTheDocument()
    expect(fromInquiry).toHaveTextContent('Maria Santos')
    expect(within(fromInquiry).getByText('Inquiry')).toBeInTheDocument()
    expect(within(fromInquiry).getByText('Voided')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'New sale' })).toHaveAttribute('href', '/admin/sales/new')
  })

  it('starts on today and changes the period for someone with the Sales module', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Owner'), [LIST]: () => paged([saleSummary()], 45) })
    renderApp('/admin/sales')
    await rows()
    expect(api.callsTo(LIST)[0].url.searchParams.get('period')).toBe('today')
    expect(screen.queryByText("Showing today's sales.")).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('page')).toBe('2'))
    await user.click(screen.getByRole('button', { name: 'This month' }))

    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('period')).toBe('month'))
    expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('page')).toBe('1')
    expect(screen.getByRole('button', { name: 'This month' })).toHaveAttribute('aria-pressed', 'true')
  })

  it("shows staff today's sales only, with no period to choose", async () => {
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([saleSummary()]) })

    renderApp('/admin/sales')
    await rows()

    expect(screen.getByText("Showing today's sales.")).toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Period' })).not.toBeInTheDocument()
    expect(api.callsTo(LIST)[0].url.searchParams.has('period')).toBe(false)
  })

  it('filters by source and customer', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([saleSummary()]) })
    renderApp('/admin/sales')
    await rows()

    await user.selectOptions(screen.getByLabelText('Source'), 'Phone')
    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('source')).toBe('Phone'))
    await user.type(screen.getByLabelText('Search customer'), 'maria')

    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('search')).toBe('maria'))
    expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('source')).toBe('Phone')
  })

  it('sorts on the server by the clicked column', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([saleSummary()]) })
    renderApp('/admin/sales')
    await rows()
    expect(api.callsTo(LIST)[0].url.searchParams.has('sort')).toBe(false)
    expect(screen.getByRole('columnheader', { name: 'Time' })).toHaveAttribute('aria-sort', 'descending')

    await user.click(screen.getByRole('button', { name: 'Total' }))

    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('sort')).toBe('total'))
    expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('dir')).toBe('asc')
  })

  it('sorts from a dropdown on a phone', async () => {
    stubPhone()
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [LIST]: () => paged([saleSummary()]) })
    renderApp('/admin/sales')

    await user.selectOptions(await screen.findByLabelText('Sort by'), 'Customer, ascending')

    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('sort')).toBe('customer'))
  })

  it('says when there are no sales and when they cannot be loaded', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [LIST]: ({ url }) => (url.searchParams.get('period') === 'all' ? jsonResponse(500, {}) : paged([])),
    })
    renderApp('/admin/sales')
    expect(await screen.findByText('No sales found.')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'All time' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the sales. Please try again.')
  })

  it.each(['/admin/sales', '/admin/sales/new', '/admin/sales/s1'])('closes %s to a role without Record sales', async (url) => {
    mockApi(signedIn('Investor'))

    renderApp(url)

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})

describe('SalesPage, senior/PWD discount', () => {
  it('badges discounted sales and filters by discount', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Owner'),
      [LIST]: () => paged([saleSummary({ discountType: 'Senior' }), saleSummary({ id: 's2', discountType: 'Pwd' }), saleSummary({ id: 's3' })], 45),
    })
    renderApp('/admin/sales')
    const [senior, pwd, none] = await rows()
    expect(within(senior).getByText('Senior')).toBeInTheDocument()
    expect(within(pwd).getByText('PWD')).toBeInTheDocument()
    expect(within(none).queryByText(/Senior|PWD/)).not.toBeInTheDocument()
    expect(api.callsTo(LIST)[0].url.searchParams.get('discount') ?? '').toBe('')

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('page')).toBe('2'))
    await user.selectOptions(screen.getByLabelText('Discount'), 'Any discount')

    await waitFor(() => expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('discount')).toBe('any'))
    expect(api.callsTo(LIST).slice(-1)[0].url.searchParams.get('page')).toBe('1')
  })
})

describe('SalesPage, payment', () => {
  it('has a Paid by column after Source', async () => {
    mockApi({
      ...signedIn('Owner'),
      [LIST]: () => paged([saleSummary({ paymentMethod: 'BankTransfer' }), saleSummary({ id: 's2', paymentMethod: null })]),
    })

    renderApp('/admin/sales')

    const [transfer, older] = await rows()
    expect(within(transfer).getByText('Bank transfer')).toHaveAttribute('data-label', 'Paid by')
    expect(within(older).getByText('Not recorded')).toBeInTheDocument()
    const headers = screen.getAllByRole('columnheader').map((header) => header.textContent)
    expect(headers.indexOf('Paid by')).toBe(headers.indexOf('Source') + 1)
  })

  it('filters and sorts by payment', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Owner'), [LIST]: () => paged([saleSummary()], 45) })
    renderApp('/admin/sales')
    await rows()
    const last = () => api.callsTo(LIST).slice(-1)[0].url.searchParams
    const select = screen.getByLabelText('Paid by')
    expect(within(select).getAllByRole('option').map((option) => option.textContent)).toEqual([
      'All payments', 'Cash', 'GCash', 'Maya', 'Card', 'Bank transfer', 'Other', 'Not recorded',
    ])

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(last().get('page')).toBe('2'))
    await user.selectOptions(select, 'Not recorded')
    await waitFor(() => expect(last().get('payment')).toBe('none'))
    expect(last().get('page')).toBe('1')

    await user.click(screen.getByRole('button', { name: 'Paid by' }))
    await waitFor(() => expect(last().get('sort')).toBe('payment'))
  })
})
