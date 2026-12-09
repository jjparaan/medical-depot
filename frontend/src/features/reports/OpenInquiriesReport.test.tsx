import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useAuth } from '@/features/auth'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { downloadCsv } from './csv'
import { OpenInquiriesReport } from './OpenInquiriesReport'
import { ROUTES, openReport } from './reportsFixtures'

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

const stat = (label: string) => within(screen.getByRole('region', { name: label }))

describe('OpenInquiriesReport', () => {
  it('counts open inquiries by how long they have waited and says the period does not apply', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.open]: () => openReport() })

    renderRoute(<OpenInquiriesReport />)

    expect(await screen.findByRole('region', { name: 'Under 1 day' })).toBeInTheDocument()
    expect(stat('Under 1 day').getByText('3')).toBeInTheDocument()
    expect(stat('1 to 3 days').getByText('2')).toBeInTheDocument()
    expect(stat('3 to 7 days').getByText('1')).toBeInTheDocument()
    expect(stat('7 days or more').getByText('1')).toBeInTheDocument()
    expect(screen.getByText(/not affected by the period/i)).toBeInTheDocument()
  })

  it('lists the oldest open inquiries with status, age and item count, linking to the inbox for a user who holds inquiries', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.open]: () => openReport() })

    renderRoute(<OpenInquiriesReport />)

    const list = await screen.findByRole('list', { name: 'Oldest open inquiries' })
    const items = within(list).getAllByRole('listitem')
    expect(items).toHaveLength(2)
    expect(await within(items[0]).findByRole('link', { name: 'Ana Reyes' })).toHaveAttribute('href', '/admin/inquiries')
    expect(within(items[0]).getByText('Contacted')).toBeInTheDocument()
    expect(within(items[0]).getByText(/20 days/)).toBeInTheDocument()
    expect(within(items[0]).getByText(/2 items/)).toBeInTheDocument()
    expect(within(items[1]).getByText(/4 days/)).toBeInTheDocument()
    expect(within(items[1]).getByText(/1 item\b/)).toBeInTheDocument()
  })

  it('shows names without links to a user who cannot open the inbox', async () => {
    mockApi({ ...signedIn('Investor'), [ROUTES.open]: () => openReport() })

    renderRoute(
      <>
        <AuthProbe />
        <OpenInquiriesReport />
      </>,
    )

    // Wait until the user is known: only then does "no link" mean the permission is missing, not that sign-in is still loading.
    expect(await screen.findByText('Signed in as Test Investor')).toBeInTheDocument()
    expect(await screen.findByText('Ana Reyes')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Ana Reyes' })).not.toBeInTheDocument()
  })

  it('says so when no inquiry is open', async () => {
    mockApi({
      ...signedIn('Owner'),
      [ROUTES.open]: () => ({ under1Day: 0, oneToThreeDays: 0, threeToSevenDays: 0, sevenDaysOrMore: 0, oldest: [] }),
    })

    renderRoute(<OpenInquiriesReport />)

    expect(await screen.findByText('No open inquiries.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument()
  })

  it('exports the counts and then the oldest list', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.open]: () => openReport() })
    const user = userEvent.setup()

    renderRoute(<OpenInquiriesReport />)
    await user.click(await screen.findByRole('button', { name: 'Export CSV' }))

    const [filename, rows] = vi.mocked(downloadCsv).mock.calls[0]
    expect(filename).toBe('open-inquiries.csv')
    expect(rows).toEqual([
      ['Waiting', 'Open inquiries'],
      ['Under 1 day', 3],
      ['1 to 3 days', 2],
      ['3 to 7 days', 1],
      ['7 days or more', 1],
      [],
      ['Customer', 'Status', 'Received', 'Waiting (hours)', 'Items'],
      ['Ana Reyes', 'Contacted', '2026-11-20T02:00:00Z', 480, 2],
      ['Ben Cruz', 'New', '2026-12-05T02:00:00Z', 100, 1],
    ])
  })
})
