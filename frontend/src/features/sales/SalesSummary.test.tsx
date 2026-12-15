import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { SalesSummary } from './types'
import { SalesSummarySection } from './SalesSummary'
import { useAuth } from '@/features/auth'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const SUMMARY = 'GET /api/admin/sales/summary'

const summary = (overrides: Partial<SalesSummary> = {}): SalesSummary => ({
  period: 'month',
  from: '2026-11-30T16:00:00Z',
  revenue: 5000,
  cost: 3000,
  profit: 2000,
  margin: 0.4,
  salesCount: 7,
  ...overrides,
})

/** Shows the signed-in name once /auth/me has loaded, so a test can wait for the permissions deterministically. */
function AuthProbe() {
  const { user } = useAuth()
  return <span>{user?.fullName}</span>
}

const card = (label: string) => within(screen.getByRole('region', { name: label }))

describe('SalesSummarySection', () => {
  it('shows revenue, profit with its margin and the sales count for this month', async () => {
    const api = mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary() })
    renderRoute(<SalesSummarySection />)

    expect(await screen.findByRole('region', { name: 'Revenue' })).toBeInTheDocument()
    expect(card('Revenue').getByText('₱5,000.00')).toBeInTheDocument()
    expect(card('Profit').getByText('₱2,000.00')).toBeInTheDocument()
    expect(card('Profit').getByText('40% margin')).toBeInTheDocument()
    expect(card('Sales').getByText('7')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Cost' })).not.toBeInTheDocument()

    const group = screen.getByRole('group', { name: 'Sales period' })
    expect(within(group).getAllByRole('button').map((button) => button.textContent)).toEqual([
      'Today',
      '7 days',
      'This month',
      'All time',
    ])
    expect(within(group).getByRole('button', { name: 'This month' })).toHaveAttribute('aria-pressed', 'true')
    expect(within(group).getByRole('button', { name: 'Today' })).toHaveAttribute('aria-pressed', 'false')
    expect(api.callsTo(SUMMARY)[0].url.searchParams.get('period')).toBe('month')
  })

  it('shows one decimal when the margin is not a whole percentage', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary({ margin: 0.3333 }) })
    renderRoute(<SalesSummarySection />)

    expect(await screen.findByText('33.3% margin')).toBeInTheDocument()
  })

  it('refetches for the chosen period and updates the figures', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Owner'),
      [SUMMARY]: (request: MockRequest) =>
        request.url.searchParams.get('period') === 'today'
          ? summary({ period: 'today', revenue: 800, profit: 300, margin: 0.375, salesCount: 1 })
          : summary(),
    })
    renderRoute(<SalesSummarySection />)
    await screen.findByText('₱5,000.00')

    await user.click(screen.getByRole('button', { name: 'Today' }))

    expect(await screen.findByText('₱800.00')).toBeInTheDocument()
    expect(card('Profit').getByText('₱300.00')).toBeInTheDocument()
    expect(card('Profit').getByText('37.5% margin')).toBeInTheDocument()
    expect(card('Sales').getByText('1')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Today' })).toHaveAttribute('aria-pressed', 'true')
    expect(api.callsTo(SUMMARY).map((call) => call.url.searchParams.get('period'))).toEqual(['month', 'today'])
  })

  it('shows zero revenue and no margin hint when nothing was sold', async () => {
    mockApi({
      ...signedIn('Owner'),
      [SUMMARY]: () => summary({ revenue: 0, cost: 0, profit: 0, margin: null, salesCount: 0 }),
    })
    renderRoute(<SalesSummarySection />)

    expect(await screen.findByRole('region', { name: 'Revenue' })).toBeInTheDocument()
    expect(card('Revenue').getByText('₱0.00')).toBeInTheDocument()
    expect(card('Profit').getByText('₱0.00')).toBeInTheDocument()
    expect(screen.queryByText(/margin/)).not.toBeInTheDocument()
  })

  it('renders nothing and never calls the summary without the sales permission', async () => {
    const api = mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })
    const { container } = renderRoute(
      <>
        <AuthProbe />
        <SalesSummarySection />
      </>,
    )

    // The permissions load asynchronously; wait until the signed-in user is known before asserting the absence.
    await screen.findByText('Test Investor')

    expect(screen.queryByRole('region', { name: 'Revenue' })).not.toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Sales period' })).not.toBeInTheDocument()
    expect(container).toHaveTextContent(/^Test Investor$/)
    expect(api.callsTo(SUMMARY)).toHaveLength(0)
  })

  it('shows an alert when the figures cannot be loaded', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => jsonResponse(500, {}) })
    renderRoute(<SalesSummarySection />)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load sales figures.')
    expect(screen.getByRole('group', { name: 'Sales period' })).toBeInTheDocument()
  })
})
