import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { PermissionKey } from '@/features/auth'
import { defaultPermissions, signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import type { CashCount } from './types'

const TODAY = 'GET /api/admin/cash-counts/today'
const SAVE = 'PUT /api/admin/cash-counts/today'
const LIST = 'GET /api/admin/cash-counts'
const PAGE = '/admin/sales/cash-count'

const counted = (overrides: Partial<CashCount> = {}): CashCount => ({
  date: '2026-12-25',
  attempt: 1,
  bills1000: 2,
  bills500: 0,
  bills200: 0,
  bills100: 3,
  bills50: 0,
  bills20: 0,
  coins: 25.5,
  startingCash: 1000,
  cashOut: 50,
  cashOutReason: 'Ice',
  cashSales: 1500,
  refunds: 104.5,
  expected: 2345.5,
  counted: 2325.5,
  difference: -20,
  countedBy: 'Sam Santos',
  countedAt: '2026-12-25T10:00:00Z',
  salesChanged: false,
  differenceNow: -20,
  ...overrides,
})

const today = (count: CashCount | null = null, date = '2026-12-25') => ({ date, defaultStartingCash: 1000, count })

const page = (items: CashCount[], total = items.length) => ({ items, total, page: 1, pageSize: 20 })

type Routes = Parameters<typeof mockApi>[0]

function open(routes: Routes = {}, permissions: PermissionKey[] = defaultPermissions.Staff) {
  const user = userEvent.setup()
  const api = mockApi({ ...signedIn('Staff', 'Test Staff', permissions), [TODAY]: () => today(), ...routes })
  renderApp(PAGE)
  return { user, api }
}

const box = (label: string) => screen.getByLabelText(label)
const save = () => screen.getByRole('button', { name: 'Save count' })
const countedLine = () => screen.getByRole('status', { name: 'Counted' })
const sumLine = (term: string) => screen.getByText(term, { selector: 'dt' }).parentElement
const formShown = () => screen.findByRole('button', { name: 'Save count' })

describe('CashCountPage, counting', () => {
  it('shows the date, prefills the starting cash, totals while typing and shows no expected amount', async () => {
    const { user } = open()
    await formShown()

    expect(screen.getByRole('heading', { level: 1, name: 'Cash count' })).toBeInTheDocument()
    expect(screen.getByText('Dec 25, 2026')).toBeInTheDocument()
    expect(box('Starting cash')).toHaveValue('1000.00')
    expect(countedLine()).toHaveTextContent('₱0.00')
    await user.type(box('₱1000'), '2')
    await user.type(box('₱20'), '3')
    await user.type(box('Coins'), '0.50')

    expect(countedLine()).toHaveTextContent('₱2,060.50')
    expect(screen.getByText('₱2,000.00')).toBeInTheDocument()
    expect(screen.queryByText(/expected/i)).not.toBeInTheDocument()
    await user.type(box('₱500'), '12345')
    expect(countedLine()).toHaveTextContent('—')
  })

  it('takes only digits for the bills, and only an amount for the money', async () => {
    const { user } = open()
    await formShown()

    await user.type(box('₱500'), 'a-1e2 .')
    expect(box('₱500')).toHaveValue('12')
    for (const label of ['Coins', 'Cash taken out today']) {
      await user.type(box(label), 'x₱1,2b50.7-55')
      expect(box(label)).toHaveValue('₱1,250.75')
    }
    await user.type(box('Starting cash'), 'abc')
    expect(box('Starting cash')).toHaveValue('1000.00')
    // The reason is words.
    await user.type(box('What it was for'), 'Ice, 2 bags')
    expect(box('What it was for')).toHaveValue('Ice, 2 bags')
  })

  it('refuses a paste that does not fit as a whole, so that 1.5 never becomes 15', async () => {
    const { user } = open()
    await formShown()

    await user.click(box('₱500'))
    await user.paste('1.5')
    expect(box('₱500')).toHaveValue('')
    await user.paste(' 12 ')
    expect(box('₱500')).toHaveValue('12')
    await user.click(box('Coins'))
    await user.paste('12.345')
    expect(box('Coins')).toHaveValue('')
  })

  it('puts each message beside its field and focus on the first, sending nothing', async () => {
    const { user, api } = open({ [SAVE]: () => counted() })
    await formShown()
    await user.type(box('₱500'), '12345')
    await user.clear(box('Starting cash'))
    await user.type(box('Cash taken out today'), '50')

    await user.click(save())

    expect(box('₱500')).toHaveAccessibleDescription('Enter a whole number from 0 to 9,999.')
    expect(box('₱500')).toHaveFocus()
    expect(box('Starting cash')).toHaveAccessibleDescription('Enter the starting cash.')
    expect(box('What it was for')).toHaveAccessibleDescription('Say what the cash was for.')
    expect(api.callsTo(SAVE)).toHaveLength(0)
    await user.type(box('What it was for'), 'Ice')
    expect(box('What it was for')).not.toHaveAttribute('aria-invalid')
  })

  it('shows the server field errors and moves focus to the first', async () => {
    const { user } = open({ [SAVE]: () => jsonResponse(400, { errors: { coins: ['Too many coins.'] } }) })
    await formShown()

    await user.click(save())

    await waitFor(() => expect(box('Coins')).toHaveAccessibleDescription('Too many coins.'))
    expect(box('Coins')).toHaveFocus()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('says so when the count cannot be saved', async () => {
    const { user } = open({ [SAVE]: () => jsonResponse(500, {}) })
    await formShown()

    await user.click(save())

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the count. Please try again.')
  })

  it('sends the date it was given, then shows the whole sum and the result', async () => {
    let current: CashCount | null = null
    const { user, api } = open({ [TODAY]: () => today(current), [SAVE]: () => (current = counted()) })
    await formShown()
    await user.type(box('₱1000'), '2')
    await user.type(box('₱100'), '3')
    await user.type(box('Coins'), '25.50')
    await user.type(box('Cash taken out today'), '50')
    await user.type(box('What it was for'), ' Ice ')

    await user.click(save())

    expect(await screen.findByText('Cash count saved.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('region', { name: "Today's count" })).toHaveFocus())
    expect(api.callsTo(SAVE)[0].body).toEqual({
      date: '2026-12-25', replaces: null, bills1000: 2, bills500: 0, bills200: 0, bills100: 3, bills50: 0, bills20: 0,
      coins: 25.5, startingCash: 1000, cashOut: 50, cashOutReason: 'Ice',
    })
    expect(sumLine('Starting cash')).toHaveTextContent('₱1,000.00')
    expect(sumLine('Cash sales')).toHaveTextContent('₱1,500.00')
    expect(sumLine('Refunds')).toHaveTextContent('-₱104.50')
    expect(sumLine('Cash taken out')).toHaveTextContent('-₱50.00')
    expect(sumLine('Cash taken out')).toHaveTextContent('Ice')
    expect(sumLine('Expected')).toHaveTextContent('₱2,345.50')
    expect(sumLine('Counted')).toHaveTextContent('₱2,325.50')
    expect(screen.getByText('Short by ₱20.00')).toHaveClass('alert--info')
    expect(screen.getByText(/Counted by Sam Santos/)).toBeInTheDocument()
    expect(screen.queryByText(/Sales changed/)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Count again' })).toBeInTheDocument()
  })

  it.each([
    [0, 'The count matches', 'alert--success'],
    [35, 'Over by ₱35.00', 'alert--info'],
  ])('words a difference of %d', async (difference, sentence, tone) => {
    open({ [TODAY]: () => today(counted({ difference, differenceNow: difference })) })

    expect(await screen.findByText(sentence)).toHaveClass(tone)
  })

  it.each([
    [-70, 'It is now short by ₱70.00.'],
    [5, 'It is now over by ₱5.00.'],
    [0, 'The count now matches.'],
  ])('says when sales changed after the count (now %d)', async (differenceNow, sentence) => {
    open({ [TODAY]: () => today(counted({ salesChanged: true, differenceNow })) })

    expect(await screen.findByText(`Sales changed after this count. ${sentence}`)).toBeInTheDocument()
  })

  it('reads the count again when the page is opened again', async () => {
    let current = counted()
    const { user, api } = open({
      [TODAY]: () => today(current),
      'GET /api/admin/sales': () => page([]),
    })
    await screen.findByText('Short by ₱20.00')
    current = counted({ salesChanged: true, differenceNow: -70 })
    const menu = screen.getByRole('navigation', { name: 'Admin' })

    await user.click(within(menu).getByRole('link', { name: 'Sales list' }))
    await user.click(within(menu).getByRole('link', { name: 'Cash count' }))

    expect(await screen.findByText(/It is now short by ₱70\.00/)).toBeInTheDocument()
    expect(api.callsTo(TODAY)).toHaveLength(2)
  })

  it('counts again from the saved values, naming the count it replaces', async () => {
    let current = counted()
    const { user, api } = open({
      [TODAY]: () => today(current),
      [SAVE]: () => (current = counted({ attempt: 2, difference: 0, differenceNow: 0 })),
    })

    await user.click(await screen.findByRole('button', { name: 'Count again' }))

    expect(box('₱1000')).toHaveValue('2')
    expect(box('₱1000')).toHaveFocus()
    expect(box('Coins')).toHaveValue('25.50')
    expect(box('Starting cash')).toHaveValue('1000.00')
    expect(box('Cash taken out today')).toHaveValue('50.00')
    expect(box('What it was for')).toHaveValue('Ice')
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.getByRole('button', { name: 'Count again' })).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Count again' }))
    await user.click(save())

    expect(await screen.findByText('The count matches')).toBeInTheDocument()
    expect(api.callsTo(SAVE)[0].body).toMatchObject({ replaces: 1, bills1000: 2, coins: 25.5 })
    await waitFor(() => expect(api.callsTo(TODAY)).toHaveLength(2))
  })

  it("shows the server's sentence and the other count when someone else counted first", async () => {
    let current: CashCount | null = null
    const { user } = open({
      [TODAY]: () => today(current),
      [SAVE]: () => {
        current = counted({ countedBy: 'Ana Cruz' })
        return jsonResponse(409, { title: 'Someone already counted today. Check their count first.' })
      },
    })
    await formShown()

    await user.click(save())

    expect(await screen.findByRole('alert')).toHaveTextContent('Someone already counted today. Check their count first.')
    expect(screen.getByText(/Counted by Ana Cruz/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save count' })).not.toBeInTheDocument()
  })

  it('turns to the new day when the day has changed, keeping what was typed', async () => {
    let date = '2026-12-25'
    const { user, api } = open({
      [TODAY]: () => today(null, date),
      [SAVE]: ({ body }: MockRequest) => {
        if ((body as { date: string }).date === '2026-12-26') return counted({ date: '2026-12-26' })
        date = '2026-12-26'
        return jsonResponse(409, { title: "The day has changed. Count today's cash." })
      },
    })
    await formShown()
    await user.type(box('₱100'), '4')

    await user.click(save())

    expect(await screen.findByRole('alert')).toHaveTextContent("The day has changed. Count today's cash.")
    expect(screen.getByText('Dec 26, 2026')).toBeInTheDocument()
    expect(box('₱100')).toHaveValue('4')
    await user.click(save())
    expect(await screen.findByText('Cash count saved.')).toBeInTheDocument()
    expect(api.callsTo(SAVE)[1].body).toMatchObject({ date: '2026-12-26', replaces: null, bills100: 4 })
  })

  it('empties a recount when the day has changed: its values were yesterday\'s', async () => {
    let now = today(counted())
    const { user, api } = open({
      [TODAY]: () => now,
      [SAVE]: ({ body }: MockRequest) => {
        if ((body as { date: string }).date === '2026-12-26') return counted({ date: '2026-12-26' })
        now = { ...today(null, '2026-12-26'), defaultStartingCash: 1500 }
        return jsonResponse(409, { title: "The day has changed. Count today's cash." })
      },
    })
    await user.click(await screen.findByRole('button', { name: 'Count again' }))

    await user.click(save())

    expect(await screen.findByRole('alert')).toHaveTextContent("The day has changed. Count today's cash.")
    expect(screen.getByText('Dec 26, 2026')).toBeInTheDocument()
    for (const label of ['₱1000', '₱100', 'Coins', 'Cash taken out today', 'What it was for']) expect(box(label)).toHaveValue('')
    expect(box('₱1000')).toHaveFocus()
    expect(box('Starting cash')).toHaveValue('1500.00')
    expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument()
    await user.click(save())
    expect(await screen.findByText('Cash count saved.')).toBeInTheDocument()
    expect(api.callsTo(SAVE)[1].body).toMatchObject({ date: '2026-12-26', replaces: null, bills1000: 0, startingCash: 1500 })
  })

  it.each(['', '0'])('takes the missing reason away when cash taken out is set back to "%s"', async (back) => {
    const { user } = open()
    await formShown()
    await user.type(box('Cash taken out today'), '50')
    await user.click(save())
    expect(box('What it was for')).toHaveAccessibleDescription('Say what the cash was for.')

    await user.clear(box('Cash taken out today'))
    if (back) await user.type(box('Cash taken out today'), back)

    expect(box('What it was for')).not.toHaveAttribute('aria-invalid')
    expect(screen.queryByText('Say what the cash was for.')).not.toBeInTheDocument()
  })

  it('shows nothing taken off as a plain zero', async () => {
    open({ [TODAY]: () => today(counted({ refunds: 0, cashOut: 0, cashOutReason: null })) })
    await screen.findByText('Short by ₱20.00')

    expect(sumLine('Refunds')).toHaveTextContent(/^Refunds₱0\.00$/)
    expect(sumLine('Cash taken out')).toHaveTextContent(/^Cash taken out₱0\.00$/)
  })

  it('offers the form again when the day changes while the result is shown', async () => {
    let now = today(counted())
    const { user } = open({
      [TODAY]: () => now,
      [SAVE]: () => {
        const saved = counted({ attempt: 2 })
        // Midnight passed between the save and the next read.
        now = today(null, '2026-12-26')
        return saved
      },
    })
    await user.click(await screen.findByRole('button', { name: 'Count again' }))

    await user.click(save())

    expect(await screen.findByText('Dec 26, 2026')).toBeInTheDocument()
    expect(await formShown()).toBeInTheDocument()
    expect(box('₱1000')).toHaveValue('')
  })

  it('shows loading, then an error with Retry', async () => {
    let fail = true
    const { user } = open({ [TODAY]: () => (fail ? jsonResponse(500, {}) : today()) })

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the cash count.')
    fail = false
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await formShown()).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('CashCountPage, earlier counts', () => {
  const manager: PermissionKey[] = ['record_sales', 'sales']
  const earlier = counted({ date: '2026-12-24' })

  it('is not shown, or asked for, without the Sales permission', async () => {
    const { api } = open()
    await formShown()

    expect(screen.queryByRole('heading', { name: 'Earlier counts' })).not.toBeInTheDocument()
    expect(api.callsTo(LIST)).toHaveLength(0)
  })

  it('lists them, and a row opens into the full count', async () => {
    const changed = counted({ date: '2026-12-23', difference: 0, salesChanged: true, differenceNow: -10, countedBy: 'Ana Cruz' })
    const { user } = open({ [LIST]: () => page([earlier, changed]) }, manager)

    const table = within(await screen.findByRole('table', { name: 'Earlier counts' }))
    expect(table.getAllByRole('columnheader').map((cell) => cell.textContent)).toEqual(
      ['Date', 'Expected', 'Counted', 'Difference', 'Counted by', 'Show details'],
    )
    const [first, second] = table.getAllByRole('row').slice(1)
    for (const text of ['Dec 24, 2026', '₱2,345.50', '₱2,325.50', 'Short ₱20.00', 'Sam Santos']) expect(first).toHaveTextContent(text)
    expect(second).toHaveTextContent('Matches')
    expect(second).toHaveTextContent('Sales changed')

    const toggle = table.getByRole('button', { name: 'Details for Dec 24, 2026' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await user.click(toggle)

    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(table.getByText('Short by ₱20.00')).toBeInTheDocument()
    expect(table.getByText('Cash sales', { selector: 'dt' })).toBeInTheDocument()
    await user.click(toggle)
    expect(table.queryByText('Short by ₱20.00')).not.toBeInTheDocument()
  })

  it('filters by day, sorts and pages', async () => {
    const { user, api } = open({ [LIST]: () => page([earlier], 45) }, manager)
    await screen.findByRole('table', { name: 'Earlier counts' })
    const asked = () => Object.fromEntries(api.callsTo(LIST).slice(-1)[0].url.searchParams)
    expect(asked()).toEqual({ page: '1' })

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(asked()).toEqual({ page: '2' }))

    await user.click(screen.getByRole('button', { name: 'Difference' }))
    await waitFor(() => expect(asked()).toEqual({ page: '1', sort: 'difference', dir: 'asc' }))

    await user.click(screen.getByRole('button', { name: /^From/ }))
    await user.click(screen.getByRole('button', { name: /^\w+ 1, / }))
    await waitFor(() => expect(asked()).toMatchObject({ page: '1', from: expect.stringMatching(/-01$/) }))
    await user.click(screen.getByRole('button', { name: 'Clear From' }))
    await user.click(screen.getByRole('button', { name: /^To/ }))
    await user.click(screen.getByRole('button', { name: /^\w+ 1, / }))
    await waitFor(() => expect(asked()).toMatchObject({ to: expect.stringMatching(/-01$/) }))
    expect(asked()).not.toHaveProperty('from')
  })

  it('says when there are none, and offers Retry when they cannot be loaded', async () => {
    let fail = true
    const { user } = open({ [LIST]: () => (fail ? jsonResponse(500, {}) : page([])) }, manager)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the earlier counts.')
    fail = false
    await user.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await screen.findByText('No counts found.')).toBeInTheDocument()
  })
})
