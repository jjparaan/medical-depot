import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { ROUTES, reportOptions, reportsServer } from './reportsFixtures'

describe('ReportsPage', () => {
  it('shows one report at a time behind five tabs, starting on Top products', async () => {
    const server = mockApi({ ...signedIn('Owner'), ...reportsServer() })

    renderApp('/admin/reports')

    expect(await screen.findByRole('heading', { name: 'Most inquired products' })).toBeInTheDocument()
    const tabs = within(screen.getByRole('navigation', { name: 'Reports' }))
    expect(tabs.getAllByRole('link').map((a) => a.textContent)).toEqual([
      'Top products', 'Demand vs stock', 'Inquiry volume', 'Open inquiries', 'Daily sales',
    ])
    expect(tabs.getByRole('link', { name: 'Top products' })).toHaveAttribute('aria-current', 'page')
    expect(screen.queryByRole('heading', { name: 'Demand vs stock' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: '30 days' })).toHaveAttribute('aria-pressed', 'true')
    expect(server.callsTo(ROUTES.top)[0].url.searchParams.get('range')).toBe('30')
    expect(server.callsTo(ROUTES.demand)).toHaveLength(0)
    expect(server.callsTo(ROUTES.volume)).toHaveLength(0)
    expect(server.callsTo(ROUTES.open)).toHaveLength(0)
    expect(server.callsTo(ROUTES.dailySales)).toHaveLength(0)
  })

  it('opens the report its tab names, and hides the period on Open inquiries', async () => {
    mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const user = userEvent.setup()
    renderApp('/admin/reports')
    const tabs = within(await screen.findByRole('navigation', { name: 'Reports' }))

    await user.click(tabs.getByRole('link', { name: 'Open inquiries' }))

    expect(await screen.findByRole('heading', { name: 'Open inquiries by age' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Most inquired products' })).not.toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Period' })).not.toBeInTheDocument()
    expect(tabs.getByRole('link', { name: 'Open inquiries' })).toHaveAttribute('aria-current', 'page')
    expect(tabs.getByRole('link', { name: 'Top products' })).not.toHaveAttribute('aria-current')
  })

  it('starts on the report named in the address, or Top products when the name is unknown', async () => {
    mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const volume = renderApp('/admin/reports?report=volume')
    expect(await screen.findByRole('heading', { name: 'Inquiry volume' })).toBeInTheDocument()
    volume.unmount()

    renderApp('/admin/reports?report=nonsense')
    expect(await screen.findByRole('heading', { name: 'Most inquired products' })).toBeInTheDocument()
  })

  it('offers the configured ranges and starts on the configured default', async () => {
    mockApi({
      ...signedIn('Owner'),
      ...reportsServer({ [ROUTES.options]: () => reportOptions({ rangeDays: [14, 60], defaultDays: 14 }) }),
    })

    renderApp('/admin/reports')

    const group = await screen.findByRole('group', { name: 'Period' })
    expect(within(group).getAllByRole('button').map((b) => b.textContent)).toEqual(['14 days', '60 days', 'All time'])
    expect(within(group).getByRole('button', { name: '14 days' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('keeps the chosen period when you change tab', async () => {
    const server = mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const user = userEvent.setup()
    renderApp('/admin/reports')
    await screen.findByRole('table', { name: 'Most inquired products, 30 days' })

    await user.click(screen.getByRole('button', { name: '7 days' }))
    await screen.findByRole('table', { name: 'Most inquired products, 7 days' })
    await user.click(screen.getByRole('link', { name: 'Demand vs stock' }))
    await screen.findByRole('region', { name: 'Demand vs stock' })

    const ranges = (key: string) => server.callsTo(key).map((c) => c.url.searchParams.get('range'))
    expect(ranges(ROUTES.top)).toEqual(['30', '7'])
    await waitFor(() => expect(ranges(ROUTES.demand)).toEqual(['7']))
    expect(screen.getByRole('button', { name: '7 days' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('keeps the tabs usable when a report fails, and the failed one can retry', async () => {
    let demandCalls = 0
    mockApi({
      ...signedIn('Owner'),
      ...reportsServer({
        [ROUTES.demand]: () => (++demandCalls === 1 ? jsonResponse(500, { title: 'boom' }) : []),
      }),
    })
    const user = userEvent.setup()

    renderApp('/admin/reports?report=demand')

    const demand = await screen.findByRole('region', { name: 'Demand vs stock' })
    expect(await within(demand).findByRole('alert')).toHaveTextContent('Could not load this report.')
    expect(screen.getByRole('link', { name: 'Top products' })).toBeInTheDocument()
    await user.click(within(demand).getByRole('button', { name: 'Retry' }))
    await waitFor(() => expect(within(demand).queryByRole('alert')).not.toBeInTheDocument())
  })

  it('shows an error with Retry when the options cannot be loaded', async () => {
    let calls = 0
    mockApi({
      ...signedIn('Owner'),
      ...reportsServer({ [ROUTES.options]: () => (++calls === 1 ? jsonResponse(500, { title: 'boom' }) : reportOptions()) }),
    })
    const user = userEvent.setup()

    renderApp('/admin/reports')
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the reports.')
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    // The heading is there while loading too: the tabs show that the reports came.
    expect(await screen.findByRole('navigation', { name: 'Reports' })).toBeInTheDocument()
  })

  it('keeps its title while loading and when loading fails', async () => {
    let answer: (response: unknown) => void = () => {}
    const pending = new Promise((resolve) => (answer = resolve))
    mockApi({ ...signedIn('Owner'), ...reportsServer({ [ROUTES.options]: () => pending }) })

    renderApp('/admin/reports')

    expect(await screen.findByText('Loading reports…')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Reports' })).toBeInTheDocument()

    answer(jsonResponse(500, { title: 'boom' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the reports.')
    expect(screen.getByRole('heading', { name: 'Reports' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})

describe('Reports access', () => {
  it('puts a Reports link in the sidebar for an owner and an investor, after Inquiries', async () => {
    mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const owner = renderApp('/admin/reports')

    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    // Products and Purchasing are folded under Inventory, the sales pages under Sales, and Users under Administration.
    const sales = within(nav).getByRole('button', { name: 'Sales' })
    // The links and the Sales group's button, in the order they are on screen.
    const entries = Array.from(nav.querySelectorAll('a, button')).filter((entry) => !entry.closest('[hidden]'))
    expect(entries.map((entry) => entry.textContent).slice(0, 5)).toEqual([
      'Dashboard', 'Inventory', 'Inquiries', 'Sales', 'Reports',
    ])
    expect(entries[3]).toBe(sales)
    expect(within(nav).getByRole('link', { name: 'Reports' })).toHaveAttribute('href', '/admin/reports')
    owner.unmount()

    mockApi({ ...signedIn('Investor'), ...reportsServer() })
    renderApp('/admin/reports')

    expect(await screen.findByRole('link', { name: 'Reports' })).toBeInTheDocument()
    expect(await screen.findByRole('navigation', { name: 'Reports' })).toBeInTheDocument()
  })

  it('has no Reports link for staff, and the page is refused', async () => {
    mockApi({ ...signedIn('Staff'), ...reportsServer() })

    renderApp('/admin/reports')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument()
  })
})
