import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { ROUTES, reportOptions, reportsServer } from './reportsFixtures'

describe('ReportsPage', () => {
  it('shows the four reports and starts on the default range', async () => {
    const server = mockApi({ ...signedIn('Owner'), ...reportsServer() })

    renderApp('/admin/reports')

    expect(await screen.findByRole('heading', { name: 'Reports' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Most inquired products' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Demand vs stock' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Inquiry volume' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Open inquiries by age' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: '30 days' })).toHaveAttribute('aria-pressed', 'true')
    expect(server.callsTo(ROUTES.top)[0].url.searchParams.get('range')).toBe('30')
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

  it('refetches the three period reports when the range changes, but not the open-inquiries report', async () => {
    const server = mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const user = userEvent.setup()
    renderApp('/admin/reports')
    await screen.findByRole('heading', { name: 'Open inquiries by age' })
    await screen.findByRole('table', { name: 'Most inquired products, 30 days' })

    await user.click(screen.getByRole('button', { name: '7 days' }))
    await screen.findByRole('table', { name: 'Most inquired products, 7 days' })
    await user.click(screen.getByRole('button', { name: 'All time' }))
    await screen.findByRole('table', { name: 'Most inquired products, All time' })

    const ranges = (key: string) => server.callsTo(key).map((c) => c.url.searchParams.get('range'))
    expect(ranges(ROUTES.top)).toEqual(['30', '7', 'all'])
    expect(ranges(ROUTES.demand)).toEqual(['30', '7', 'all'])
    expect(ranges(ROUTES.volume)).toEqual(['30', '7', 'all'])
    expect(server.callsTo(ROUTES.open)).toHaveLength(1)
    expect(screen.getByRole('button', { name: 'All time' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('keeps the other reports when one fails, and the failed one can retry', async () => {
    let demandCalls = 0
    mockApi({
      ...signedIn('Owner'),
      ...reportsServer({
        [ROUTES.demand]: () => (++demandCalls === 1 ? jsonResponse(500, { title: 'boom' }) : []),
      }),
    })
    const user = userEvent.setup()

    renderApp('/admin/reports')

    const demand = await screen.findByRole('region', { name: 'Demand vs stock' })
    expect(await within(demand).findByRole('alert')).toHaveTextContent('Could not load this report.')
    expect(await screen.findByRole('table', { name: 'Most inquired products, 30 days' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Open inquiries by age' })).toBeInTheDocument()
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

    expect(await screen.findByRole('heading', { name: 'Reports' })).toBeInTheDocument()
  })
})

describe('Reports access', () => {
  it('puts a Reports link in the sidebar for an owner and an investor, after Inquiries', async () => {
    mockApi({ ...signedIn('Owner'), ...reportsServer() })
    const owner = renderApp('/admin/reports')

    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    // Products and Purchasing are folded under Inventory, and Users under Administration.
    expect(within(nav).getAllByRole('link').map((a) => a.textContent).slice(0, 4)).toEqual([
      'Dashboard', 'Inquiries', 'Sales', 'Reports',
    ])
    expect(within(nav).getByRole('link', { name: 'Reports' })).toHaveAttribute('href', '/admin/reports')
    owner.unmount()

    mockApi({ ...signedIn('Investor'), ...reportsServer() })
    renderApp('/admin/reports')

    expect(await screen.findByRole('link', { name: 'Reports' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Reports' })).toBeInTheDocument()
  })

  it('has no Reports link for staff, and the page is refused', async () => {
    mockApi({ ...signedIn('Staff'), ...reportsServer() })

    renderApp('/admin/reports')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument()
  })
})
