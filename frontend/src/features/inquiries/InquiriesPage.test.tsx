import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import type { Inquiry, InquiryCustomer } from './types'
import { todayInManila } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { pickDate } from '@/shared/test/datePicker'
import { paged, sale, saleDraft } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp, renderRoute } from '@/shared/test/render'
import { InquiriesPage } from './InquiriesPage'

const INQUIRIES = 'GET /api/admin/inquiries'
const CUSTOMERS = 'GET /api/admin/inquiries/customers'
const BULK = 'PUT /api/admin/inquiries/status'
const COUNT = 'GET /api/admin/inquiries/follow-up-count'

// Every render of the page asks for the due count; tests that do not care about it get zero.
const followUpCount = { [COUNT]: () => ({ due: 0 }) }

const inquiry = (overrides: Partial<Inquiry> = {}): Inquiry => ({
  id: 'i1',
  customerName: 'Maria Santos',
  phone: '0917 123 4567',
  email: 'maria@example.com',
  message: 'Is it available today?',
  status: 'New',
  createdAt: '2026-03-01T10:00:00Z',
  items: [
    { productId: '00000000-0000-4000-8000-0000000000b1', productName: 'Digital BP Monitor', quantity: 1, isPrescriptionOnly: false },
    { productId: '00000000-0000-4000-8000-0000000000b2', productName: 'Amoxicillin 500mg', quantity: 2, isPrescriptionOnly: true },
  ],
  sale: null,
  followUpOn: null,
  notes: [],
  ...overrides,
})

// A customer with exactly the given visible inquiries; the header counts default to those inquiries.
const customer = (inquiries: Inquiry[], overrides: Partial<InquiryCustomer> = {}): InquiryCustomer => {
  const first = inquiries[0]
  const count = (status: Inquiry['status']) => inquiries.filter((i) => i.status === status).length
  return {
    key: `c-${first.id}`,
    customerName: first.customerName,
    phones: [first.phone],
    emails: first.email ? [first.email] : [],
    totalInquiries: inquiries.length,
    newCount: count('New'),
    contactedCount: count('Contacted'),
    closedCount: count('Closed'),
    latestAt: first.createdAt,
    inquiries,
    ...overrides,
  }
}

const lastParams = (api: ReturnType<typeof mockApi>, route: string) => {
  const calls = api.callsTo(route)
  return calls[calls.length - 1].url.searchParams
}

const juanInquiries = [
  inquiry({ id: 'j1', customerName: 'Juan Dela Cruz', phone: '0999 000 1111', email: null, message: null, createdAt: '2026-03-05T10:00:00Z' }),
  inquiry({ id: 'j2', customerName: 'Juan Dela Cruz', phone: '0999 000 1111', email: null, message: null, createdAt: '2026-03-04T10:00:00Z' }),
  inquiry({ id: 'j3', customerName: 'Juan Dela Cruz', phone: '0999 000 1111', email: null, message: 'Second ask', status: 'Contacted', createdAt: '2026-03-03T10:00:00Z' }),
]

describe('InquiriesPage grouped view', () => {
  it('groups by customer by default with counts, contact links and the single inquiry expanded', async () => {
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry()])], { pageSize: 20 }),
    })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    expect(screen.getByRole('checkbox', { name: 'Group by customer' })).toBeChecked()
    expect(lastParams(api, CUSTOMERS).get('status')).toBe('New')
    expect(within(list).getByText('Maria Santos')).toBeInTheDocument()
    expect(within(list).getByRole('link', { name: '0917 123 4567' })).toHaveAttribute('href', 'tel:09171234567')
    expect(within(list).getByRole('link', { name: 'maria@example.com' })).toHaveAttribute('href', 'mailto:maria@example.com')
    expect(within(list).getByText('1 inquiry')).toBeInTheDocument()
    expect(within(list).getByText('1 new')).toBeInTheDocument()
    // The only inquiry is shown without an extra click.
    expect(within(list).getByRole('button', { name: 'Hide inquiries for Maria Santos' })).toHaveAttribute('aria-expanded', 'true')
    expect(within(list).getByText('Is it available today?')).toBeInTheDocument()
    expect(within(list).getByText(/1 × Digital BP Monitor/)).toBeInTheDocument()
    expect(within(list).getByText(/2 × Amoxicillin 500mg/)).toBeInTheDocument()
    expect(within(list).getByText('Rx')).toBeInTheDocument()
  })

  it('shows whole-history counts and keeps a multi-inquiry customer collapsed until expanded', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () =>
        paged([
          customer(juanInquiries, {
            phones: ['0999 000 1111', '0888 222 3333'],
            emails: ['juan@example.com'],
            totalInquiries: 10,
            newCount: 3,
            contactedCount: 2,
            closedCount: 5,
          }),
        ]),
    })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    expect(within(list).getByText('10 inquiries')).toBeInTheDocument()
    expect(within(list).getByText('3 new')).toBeInTheDocument()
    expect(within(list).getByText('2 contacted')).toBeInTheDocument()
    expect(within(list).getByText('5 closed')).toBeInTheDocument()
    expect(within(list).getByRole('link', { name: '0888 222 3333' })).toHaveAttribute('href', 'tel:08882223333')
    expect(within(list).getByRole('link', { name: 'juan@example.com' })).toHaveAttribute('href', 'mailto:juan@example.com')

    const toggle = within(list).getByRole('button', { name: 'Show inquiries for Juan Dela Cruz' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    expect(within(list).queryByRole('list', { name: 'Inquiries for Juan Dela Cruz' })).not.toBeInTheDocument()
    expect(within(list).queryByText('Second ask')).not.toBeInTheDocument()

    await user.click(toggle)

    const rows = within(list).getByRole('list', { name: 'Inquiries for Juan Dela Cruz' })
    expect(within(rows).getAllByRole('listitem').filter((li) => li.classList.contains('inquiry-row'))).toHaveLength(3)
    expect(within(rows).getByText('Second ask')).toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Hide inquiries for Juan Dela Cruz' })).toHaveAttribute('aria-expanded', 'true')

    await user.click(within(list).getByRole('button', { name: 'Hide inquiries for Juan Dela Cruz' }))
    expect(within(list).queryByText('Second ask')).not.toBeInTheDocument()
  })

  it('expands a customer with one visible inquiry even if their history is longer', async () => {
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry()], { totalInquiries: 7, newCount: 1, closedCount: 6 })]),
    })

    renderApp('/admin/inquiries')

    expect(await screen.findByText('7 inquiries')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Hide inquiries for Maria Santos' })).toHaveAttribute('aria-expanded', 'true')
  })

  it('marks all visible new inquiries of a customer as contacted with one request', async () => {
    const user = userEvent.setup()
    let contacted = false
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () =>
        paged(contacted ? [] : [customer(juanInquiries, { totalInquiries: 10, newCount: 5, contactedCount: 1, closedCount: 4 })]),
      [BULK]: () => {
        contacted = true
        return { updated: 2 }
      },
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'Mark all new as contacted for Juan Dela Cruz' }))

    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
    expect(api.callsTo(BULK)).toHaveLength(1)
    // Only the visible New inquiries (j1, j2), not the Contacted one and not the rest of the history.
    expect(api.callsTo(BULK)[0].body).toEqual({ ids: ['j1', 'j2'], status: 'Contacted' })
  })

  it('offers no bulk action when fewer than two new inquiries are visible', async () => {
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([juanInquiries[0], juanInquiries[2]], { newCount: 4 })]),
    })

    renderApp('/admin/inquiries')

    await screen.findByRole('list', { name: 'Customers' })
    expect(screen.queryByRole('button', { name: /Mark all new as contacted/ })).not.toBeInTheDocument()
  })

  it('shows the update alert when the bulk request fails', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer(juanInquiries)]),
      [BULK]: () => jsonResponse(500, { title: 'boom' }),
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'Mark all new as contacted for Juan Dela Cruz' }))

    expect(await screen.findByText(/Could not update the inquiry/)).toBeInTheDocument()
  })

  it('neutralises hostile email values in the mailto link', async () => {
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry({ email: 'a@b.c?cc=evil@x.com&subject=Hi' })])]),
    })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    const link = within(list).getByRole('link', { name: 'a@b.c?cc=evil@x.com&subject=Hi' })
    expect(link).toHaveAttribute('href', 'mailto:a@b.c%3Fcc%3Devil@x.com%26subject%3DHi')
  })

  it('keeps only digits and plus in the tel link but shows the original phone text', async () => {
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry({ phone: '+63 (917);ext=1,2#' })])]),
    })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    expect(within(list).getByRole('link', { name: '+63 (917);ext=1,2#' })).toHaveAttribute('href', 'tel:+6391712')
  })

  it('shows the phone as plain text when nothing dialable remains', async () => {
    mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry({ phone: 'abc' })])]),
    })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    expect(within(list).getByText('abc')).toBeInTheDocument()
    expect(within(list).queryByRole('link', { name: 'abc' })).not.toBeInTheDocument()
  })

  it('filters by status', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), ...followUpCount, [CUSTOMERS]: () => paged([customer([inquiry()])]) })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })

    await user.click(screen.getByRole('button', { name: 'Contacted' }))
    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('status')).toBe('Contacted'))
    expect(screen.getByRole('button', { name: 'Contacted' })).toHaveAttribute('aria-pressed', 'true')

    await user.click(screen.getByRole('button', { name: 'All' }))
    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('status')).toBeNull())
  })

  it('marks an inquiry as contacted and refreshes the list', async () => {
    const user = userEvent.setup()
    let current = inquiry()
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged(current.status === 'New' ? [customer([current])] : []),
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
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () =>
        paged([
          customer([inquiry({ status: 'Contacted' })]),
          customer([inquiry({ id: 'i2', customerName: 'Juan Dela Cruz', status: 'Closed' })]),
        ]),
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'All' }))

    expect(await screen.findByRole('button', { name: 'Close for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Juan Dela Cruz' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Close for Juan Dela Cruz' })).not.toBeInTheDocument()
  })

  it('shows an empty state', async () => {
    mockApi({ ...signedIn('Staff'), ...followUpCount, [CUSTOMERS]: () => paged([]) })
    renderApp('/admin/inquiries')
    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
  })

  it('refuses investors', async () => {
    mockApi({ ...signedIn('Investor') })
    renderApp('/admin/inquiries')
    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})

describe('InquiriesPage flat view', () => {
  const flatRoutes = (items: Inquiry[]) => ({
    ...signedIn('Staff'), ...followUpCount,
    [CUSTOMERS]: () => paged([customer(items)]),
    [INQUIRIES]: () => paged(items, { pageSize: 20 }),
  })

  it('lists compact rows with the customer name and contact links when grouping is off', async () => {
    const user = userEvent.setup()
    const api = mockApi(
      flatRoutes([inquiry(), inquiry({ id: 'i2', customerName: 'Juan Dela Cruz', phone: '0999 000 1111', email: null, message: null })]),
    )
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })

    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))

    const list = await screen.findByRole('list', { name: 'Inquiries' })
    expect(screen.queryByRole('list', { name: 'Customers' })).not.toBeInTheDocument()
    expect(lastParams(api, INQUIRIES).get('status')).toBe('New')
    expect(within(list).getByText('Maria Santos')).toBeInTheDocument()
    expect(within(list).getByText('Juan Dela Cruz')).toBeInTheDocument()
    expect(within(list).getByRole('link', { name: '0917 123 4567' })).toHaveAttribute('href', 'tel:09171234567')
    expect(within(list).getByRole('link', { name: 'maria@example.com' })).toHaveAttribute('href', 'mailto:maria@example.com')
    expect(within(list).getByText('Is it available today?')).toBeInTheDocument()
    expect(within(list).getAllByText(/2 × Amoxicillin 500mg/)).toHaveLength(2)
  })

  it('keeps the contact-value protections in the flat view', async () => {
    const user = userEvent.setup()
    mockApi(flatRoutes([inquiry({ email: 'a@b.c?cc=evil@x.com&subject=Hi', phone: '+63 (917);ext=1,2#' }), inquiry({ id: 'i2', phone: 'abc', email: null })]))
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })

    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))

    const list = await screen.findByRole('list', { name: 'Inquiries' })
    expect(within(list).getByRole('link', { name: 'a@b.c?cc=evil@x.com&subject=Hi' })).toHaveAttribute(
      'href',
      'mailto:a@b.c%3Fcc%3Devil@x.com%26subject%3DHi',
    )
    expect(within(list).getByRole('link', { name: '+63 (917);ext=1,2#' })).toHaveAttribute('href', 'tel:+6391712')
    expect(within(list).getByText('abc')).toBeInTheDocument()
    expect(within(list).queryByRole('link', { name: 'abc' })).not.toBeInTheDocument()
  })

  it('runs per-row actions and refreshes', async () => {
    const user = userEvent.setup()
    let current = inquiry()
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([current])]),
      [INQUIRIES]: () => paged(current.status === 'New' ? [current] : []),
      'PUT /api/admin/inquiries/i1/status': (request) => {
        current = { ...current, status: (request.body as { status: Inquiry['status'] }).status }
        return current
      },
    })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })
    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))

    await user.click(await screen.findByRole('button', { name: 'Close for Maria Santos' }))

    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/inquiries/i1/status')[0].body).toEqual({ status: 'Closed' })
  })

  it('filters by status and shows an empty state', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), ...followUpCount, [CUSTOMERS]: () => paged([customer([inquiry()])]), [INQUIRIES]: () => paged([]) })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })
    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))

    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Closed' }))
    await waitFor(() => expect(lastParams(api, INQUIRIES).get('status')).toBe('Closed'))
  })
})

describe('InquiriesPage search', () => {
  it('sends the debounced search term and returns to page 1', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry()])], { total: 60, pageSize: 20 }),
    })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('page')).toBe('2'))
    expect(lastParams(api, CUSTOMERS).get('search')).toBeNull()

    const callsBeforeTyping = api.callsTo(CUSTOMERS).length
    await user.type(screen.getByRole('searchbox', { name: 'Search inquiries' }), 'maria')
    // Debounced: typing five characters must not fire five requests.
    expect(api.callsTo(CUSTOMERS)).toHaveLength(callsBeforeTyping)

    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('search')).toBe('maria'))
    expect(lastParams(api, CUSTOMERS).get('page')).toBe('1')
    expect(lastParams(api, CUSTOMERS).get('status')).toBe('New')
    expect(api.callsTo(CUSTOMERS)).toHaveLength(callsBeforeTyping + 1)
  })

  it('sends the search term to the flat list too', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Staff'), ...followUpCount,
      [CUSTOMERS]: () => paged([customer([inquiry()])]),
      [INQUIRIES]: () => paged([inquiry()]),
    })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Customers' })
    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))
    await screen.findByRole('list', { name: 'Inquiries' })

    await user.type(screen.getByRole('searchbox', { name: 'Search inquiries' }), '0917')

    await waitFor(() => expect(lastParams(api, INQUIRIES).get('search')).toBe('0917'))
  })
})

describe('InquiriesPage sales', () => {
  const DRAFT = 'GET /api/admin/inquiries/i1/sale-draft'
  const RECORD = 'POST /api/admin/inquiries/i1/sale'
  const soldInquiry = () => inquiry({ status: 'Closed', sale: sale() })

  const routes = (items: Inquiry[], role: 'Staff' | 'Owner' = 'Staff') => ({
    ...signedIn(role), ...followUpCount,
    [CUSTOMERS]: () => paged([customer(items)]),
    [INQUIRIES]: () => paged(items, { pageSize: 20 }),
  })

  const views = [
    ['grouped', async () => {}],
    [
      'flat',
      async (user: ReturnType<typeof userEvent.setup>) => {
        await screen.findByRole('list', { name: 'Customers' })
        await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))
        await screen.findByRole('list', { name: 'Inquiries' })
      },
    ],
  ] as const

  describe.each(views)('in the %s view', (_name, switchView) => {
    it('offers Mark as sold with Reopen on a closed inquiry and beside Close on a new one', async () => {
      const user = userEvent.setup()
      const items = [inquiry({ status: 'Closed' }), inquiry({ id: 'i2', customerName: 'Juan Dela Cruz' })]
      mockApi({
        ...routes(items),
        [CUSTOMERS]: () => paged(items.map((item) => customer([item]))),
      })
      renderApp('/admin/inquiries')
      await switchView(user)

      expect(await screen.findByRole('button', { name: 'Mark as sold for Maria Santos' })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Reopen for Maria Santos' })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Mark as sold for Juan Dela Cruz' })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Close for Juan Dela Cruz' })).toBeInTheDocument()
    })

    it('shows a Sold badge and the sale details, with no Reopen and no Mark as sold', async () => {
      const user = userEvent.setup()
      mockApi(routes([soldInquiry()]))
      renderApp('/admin/inquiries')
      await switchView(user)

      expect(await screen.findByText('Sold')).toHaveClass('badge')
      const details = screen.getByLabelText('Sale details')
      expect(within(details).getByText('1 × Digital BP Monitor')).toBeInTheDocument()
      expect(within(details).getByText(/Sold by Test Staff on /)).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /Reopen/ })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /Mark as sold/ })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /^Close for/ })).not.toBeInTheDocument()
    })

    it('opens the Mark as sold dialog and refetches the list after recording', async () => {
      const user = userEvent.setup()
      let recorded = false
      const base = routes([inquiry({ status: 'Closed' })])
      const api = mockApi({
        ...base,
        [CUSTOMERS]: () => paged([customer([recorded ? soldInquiry() : inquiry({ status: 'Closed' })])]),
        [INQUIRIES]: () => paged([recorded ? soldInquiry() : inquiry({ status: 'Closed' })]),
        [DRAFT]: () => saleDraft(),
        [RECORD]: () => {
          recorded = true
          return sale({ total: 1225 }) // what saleDraft comes to
        },
      })
      renderApp('/admin/inquiries')
      await switchView(user)

      await user.click(await screen.findByRole('button', { name: 'Mark as sold for Maria Santos' }))
      expect(await screen.findByRole('dialog', { name: 'Mark as sold: Maria Santos' })).toBeInTheDocument()
      await user.click(await screen.findByRole('radio', { name: 'Cash' }))
      await user.click(screen.getByRole('button', { name: 'Record sale' }))

      expect(await screen.findByText('Sold')).toBeInTheDocument()
      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(api.callsTo(RECORD)).toHaveLength(1)
      expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    })

    it('explains a 409 on a stale sold row with the server sentence and refetches the list', async () => {
      const user = userEvent.setup()
      let sold = false
      const api = mockApi({
        ...signedIn('Staff'), ...followUpCount,
        [CUSTOMERS]: () => paged([customer([sold ? soldInquiry() : inquiry({ status: 'Contacted' })])]),
        [INQUIRIES]: () => paged([sold ? soldInquiry() : inquiry({ status: 'Contacted' })]),
        'PUT /api/admin/inquiries/i1/status': () => {
          sold = true
          return jsonResponse(409, { title: 'Void the sale before reopening this inquiry.' })
        },
      })
      renderApp('/admin/inquiries')
      await switchView(user)
      const loadsBefore = api.callsTo(CUSTOMERS).length + api.callsTo(INQUIRIES).length

      await user.click(await screen.findByRole('button', { name: 'Reopen for Maria Santos' }))

      expect(await screen.findByText('Void the sale before reopening this inquiry.')).toBeInTheDocument()
      expect(screen.queryByText(/Could not update the inquiry/)).not.toBeInTheDocument()
      expect(await screen.findByText('Sold')).toBeInTheDocument()
      expect(api.callsTo(CUSTOMERS).length + api.callsTo(INQUIRIES).length).toBeGreaterThan(loadsBefore)
    })

    it('still offers Close on a sold inquiry that is not Closed, so the row is never stuck open', async () => {
      const user = userEvent.setup()
      let current = inquiry({ status: 'New', sale: sale() })
      const api = mockApi({
        ...signedIn('Staff'), ...followUpCount,
        [CUSTOMERS]: () => paged([customer([current])]),
        [INQUIRIES]: () => paged([current]),
        'PUT /api/admin/inquiries/i1/status': () => {
          current = { ...current, status: 'Closed' }
          return current
        },
      })
      renderApp('/admin/inquiries')
      await switchView(user)

      expect(await screen.findByLabelText('Sale details')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: /Reopen|Mark as sold|Mark contacted/ })).not.toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: 'Close for Maria Santos' }))

      await waitFor(() => expect(screen.queryByRole('button', { name: 'Close for Maria Santos' })).not.toBeInTheDocument())
      expect(api.callsTo('PUT /api/admin/inquiries/i1/status')[0].body).toEqual({ status: 'Closed' })
    })

    it('shows Void sale on a sold inquiry to an owner only', async () => {
      const user = userEvent.setup()
      mockApi(routes([soldInquiry()], 'Owner'))
      renderApp('/admin/inquiries')
      await switchView(user)

      expect(await screen.findByRole('button', { name: 'Void sale' })).toBeInTheDocument()
    })

    it('does not show Void sale on a sold inquiry to staff', async () => {
      const user = userEvent.setup()
      const api = mockApi(routes([soldInquiry()]))
      renderApp('/admin/inquiries')
      await switchView(user)

      await screen.findByLabelText('Sale details')
      await waitFor(() => expect(api.callsTo('GET /api/auth/me').length).toBeGreaterThan(0))
      expect(screen.queryByRole('button', { name: 'Void sale' })).not.toBeInTheDocument()
    })
  })
})

describe('InquiriesPage follow-up and notes', () => {
  const routes = (items: Inquiry[]) => ({
    ...signedIn('Staff'), ...followUpCount,
    [CUSTOMERS]: () => paged([customer(items)]),
    [INQUIRIES]: () => paged(items, { pageSize: 20 }),
  })

  it('shows the follow-up control and the notes toggle on a row in the grouped view', async () => {
    mockApi(routes([inquiry()]))
    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Customers' })
    expect(within(list).getByText('No follow-up set')).toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Set follow-up for Maria Santos' })).toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Notes (0) for Maria Santos' })).toBeInTheDocument()
  })

  it('shows the follow-up control and the notes toggle on a row in the flat view', async () => {
    const user = userEvent.setup()
    mockApi(routes([inquiry()]))
    renderApp('/admin/inquiries')

    await screen.findByRole('list', { name: 'Customers' })
    await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))
    const list = await screen.findByRole('list', { name: 'Inquiries' })
    expect(within(list).getByText('No follow-up set')).toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Set follow-up for Maria Santos' })).toBeInTheDocument()
    expect(within(list).getByRole('button', { name: 'Notes (0) for Maria Santos' })).toBeInTheDocument()
  })
})

describe('InquiriesPage follow-up due filter', () => {
  const FOLLOW_UP = 'PUT /api/admin/inquiries/i1/follow-up'

  const routes = (items: Inquiry[], count: () => unknown = () => ({ due: 3 })) => ({
    ...signedIn('Staff'),
    [COUNT]: count,
    [CUSTOMERS]: () => paged([customer(items)]),
    [INQUIRIES]: () => paged(items, { pageSize: 20 }),
  })

  it('shows the due count on the chip, not pressed to begin with', async () => {
    mockApi(routes([inquiry()]))
    renderApp('/admin/inquiries')

    const chip = await screen.findByRole('button', { name: 'Follow-up due (3)' })
    expect(chip).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('refreshes the count after a follow-up is set', async () => {
    const user = userEvent.setup()
    let due = 3
    mockApi({
      ...routes([inquiry()], () => ({ due })),
      [FOLLOW_UP]: () => {
        due = 4
        return inquiry({ followUpOn: todayInManila() })
      },
    })
    renderApp('/admin/inquiries')
    await screen.findByRole('button', { name: 'Follow-up due (3)' })

    await user.click(await screen.findByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await pickDate(user, todayInManila())
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('button', { name: 'Follow-up due (4)' })).toBeInTheDocument()
  })

  it('refreshes the count after a follow-up is cleared', async () => {
    const user = userEvent.setup()
    let due = 3
    mockApi({
      ...routes([inquiry({ followUpOn: todayInManila() })], () => ({ due })),
      [FOLLOW_UP]: () => {
        due = 2
        return inquiry()
      },
    })
    renderApp('/admin/inquiries')
    await screen.findByRole('button', { name: 'Follow-up due (3)' })

    await user.click(await screen.findByRole('button', { name: 'Change follow-up for Maria Santos' }))
    await user.click(screen.getByRole('button', { name: 'Clear' }))

    expect(await screen.findByRole('button', { name: 'Follow-up due (2)' })).toBeInTheDocument()
  })

  describe.each([
    ['grouped', CUSTOMERS, async () => {}],
    [
      'flat',
      INQUIRIES,
      async (user: ReturnType<typeof userEvent.setup>) => {
        await screen.findByRole('list', { name: 'Customers' })
        await user.click(screen.getByRole('checkbox', { name: 'Group by customer' }))
        await screen.findByRole('list', { name: 'Inquiries' })
      },
    ],
  ] as const)('in the %s view', (_name, route, switchView) => {
    it('sends followUp=due without a status when the chip is chosen, and drops it when another chip is chosen', async () => {
      const user = userEvent.setup()
      const api = mockApi(routes([inquiry()]))
      renderApp('/admin/inquiries')
      await switchView(user)

      await user.click(await screen.findByRole('button', { name: 'Follow-up due (3)' }))

      await waitFor(() => expect(lastParams(api, route).get('followUp')).toBe('due'))
      expect(lastParams(api, route).get('status')).toBeNull()
      expect(screen.getByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'false')
      expect(screen.getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'false')

      // Contacted, not New: New is already cached from the first load, so it would not issue a request to inspect.
      await user.click(screen.getByRole('button', { name: 'Contacted' }))

      await waitFor(() => expect(lastParams(api, route).get('status')).toBe('Contacted'))
      expect(lastParams(api, route).get('followUp')).toBeNull()
      expect(screen.getByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'false')
      expect(screen.getByRole('button', { name: 'Contacted' })).toHaveAttribute('aria-pressed', 'true')

      await user.click(screen.getByRole('button', { name: 'New' }))

      expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'false')
    })
  })

  it('opens on the chip when the URL carries followUp=due', async () => {
    const api = mockApi(routes([inquiry()]))
    renderApp('/admin/inquiries?followUp=due')

    expect(await screen.findByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'true')
    await screen.findByRole('list', { name: 'Customers' })
    expect(api.callsTo(CUSTOMERS)[0].url.searchParams.get('followUp')).toBe('due')
    expect(api.callsTo(CUSTOMERS)[0].url.searchParams.get('status')).toBeNull()
    expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('goes back to the New chip when a link to status=New is followed while the page is open, every time', async () => {
    const user = userEvent.setup()
    mockApi(routes([inquiry()]))
    renderRoute(
      <>
        <Link to="/admin/inquiries?status=New">New inquiry bell</Link>
        <InquiriesPage />
      </>,
      { path: '/admin/inquiries', url: '/admin/inquiries' },
    )
    await screen.findByRole('list', { name: 'Customers' })

    for (const chip of ['Closed', 'Follow-up due (3)']) {
      await user.click(screen.getByRole('button', { name: chip }))
      await user.type(screen.getByRole('searchbox', { name: 'Search inquiries' }), 'zz')
      await user.click(screen.getByRole('link', { name: 'New inquiry bell' }))

      expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByRole('searchbox', { name: 'Search inquiries' })).toHaveValue('')
    }
  })

  it('selects the chip when a link to followUp=due is followed while the page is open', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes([inquiry()]))
    renderRoute(
      <>
        <Link to="/admin/inquiries?followUp=due">Follow-ups bell</Link>
        <InquiriesPage />
      </>,
      { path: '/admin/inquiries', url: '/admin/inquiries' },
    )
    expect(await screen.findByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'false')
    await screen.findByRole('list', { name: 'Customers' })

    await user.click(screen.getByRole('link', { name: 'Follow-ups bell' }))

    expect(screen.getByRole('button', { name: 'Follow-up due (3)' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByRole('button', { name: 'New' })).toHaveAttribute('aria-pressed', 'false')
    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('followUp')).toBe('due'))
    expect(lastParams(api, CUSTOMERS).get('status')).toBeNull()
  })

  it('ignores other followUp values in the URL', async () => {
    const api = mockApi(routes([inquiry()]))
    renderApp('/admin/inquiries?followUp=everything')

    await screen.findByRole('list', { name: 'Customers' })
    expect(api.callsTo(CUSTOMERS)[0].url.searchParams.get('followUp')).toBeNull()
    expect(api.callsTo(CUSTOMERS)[0].url.searchParams.get('status')).toBe('New')
  })

  it('keeps the chip usable with no number when the count request fails', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes([inquiry()], () => jsonResponse(500, { title: 'boom' })))
    renderApp('/admin/inquiries')

    const chip = await screen.findByRole('button', { name: 'Follow-up due' })
    await screen.findByRole('list', { name: 'Customers' })
    await waitFor(() => expect(api.callsTo(COUNT).length).toBeGreaterThan(0))
    expect(screen.getByRole('button', { name: 'Follow-up due' })).toBe(chip)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()

    await user.click(chip)

    await waitFor(() => expect(lastParams(api, CUSTOMERS).get('followUp')).toBe('due'))
    expect(screen.getByRole('button', { name: 'Follow-up due' })).toHaveAttribute('aria-pressed', 'true')
  })
})
