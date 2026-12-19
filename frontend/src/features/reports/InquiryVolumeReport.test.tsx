import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { downloadCsv } from './csv'
import { InquiryVolumeReport } from './InquiryVolumeReport'
import { ROUTES, volumeData, weeklyVolumeData } from './reportsFixtures'

vi.mock('./csv', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./csv')>()),
  downloadCsv: vi.fn(),
}))

beforeEach(() => vi.mocked(downloadCsv).mockClear())

describe('InquiryVolumeReport', () => {
  it('reads out the total, the change on the period before and the key numbers first', async () => {
    const server = mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    expect(await screen.findByText('7 inquiries in the last 7 days, up from 3 in the period before.')).toBeInTheDocument()
    const stats = screen.getAllByRole('term').map((t) => t.textContent)
    expect(stats).toEqual(['Busiest day', 'Busiest weekday', 'Average per day'])
    expect(screen.getByText('Busiest day').closest('div')).toHaveTextContent('9 Dec 5 inquiries')
    expect(screen.getByText('Busiest weekday').closest('div')).toHaveTextContent('Wednesday 5 of 7')
    expect(screen.getByText('2.3')).toBeInTheDocument() // 7 inquiries over 3 days
    expect(server.callsTo(ROUTES.volume)[0].url.searchParams.get('range')).toBe('7')
  })

  it('draws one labelled column per day scaled to the busiest, a thin tick for a day with none, and marks the busiest', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    const busiest = await screen.findByRole('listitem', { name: '9 Dec: 5 inquiries' })
    const bar = (item: HTMLElement) => item.querySelector<HTMLElement>('.vol-bar')!
    expect(bar(busiest).style.height).toBe('100%')
    expect(bar(busiest)).toHaveClass('vol-bar--peak')
    expect(within(busiest).getByText('5')).toBeInTheDocument()
    const quieter = screen.getByRole('listitem', { name: '7 Dec: 2 inquiries' })
    expect(bar(quieter).style.height).toBe('40%')
    expect(bar(quieter)).not.toHaveClass('vol-bar--peak')
    const none = screen.getByRole('listitem', { name: '8 Dec: 0 inquiries' })
    expect(bar(none)).toHaveClass('vol-bar--zero')
    expect(bar(none).style.height).toBe('')
  })

  it('labels weekly columns by the week they start, says "1 inquiry" in the singular and has no comparison for all time', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => weeklyVolumeData() })

    renderRoute(<InquiryVolumeReport range="all" />)

    expect(await screen.findByRole('listitem', { name: 'Week of 30 Nov: 1 inquiry' })).toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: 'Week of 7 Dec: 3 inquiries' })).toBeInTheDocument()
    expect(screen.getByText('4 inquiries in total.')).toBeInTheDocument()
    expect(screen.getAllByRole('term').map((t) => t.textContent)).toEqual(['Busiest week', 'Busiest weekday', 'Average per week'])
  })

  it('says when everything came lately, so a long empty stretch is not misread', async () => {
    const days = Array.from({ length: 14 }, (_, i) => ({ start: `2026-12-${String(i + 1).padStart(2, '0')}`, count: i >= 11 ? 1 : 0 }))
    mockApi({
      ...signedIn('Owner'),
      [ROUTES.volume]: () => ({ total: 3, granularity: 'Day', buckets: days, weekdays: [1, 1, 1, 0, 0, 0, 0], previousTotal: 3 }),
    })

    renderRoute(<InquiryVolumeReport range={14} />)

    expect(
      await screen.findByText('3 inquiries in the last 14 days, the same as the period before (3). All of them came in the last 3 days.'),
    ).toBeInTheDocument()
  })

  it('shows the weekday totals as columns, Monday first, with the busiest marked', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    const week = await screen.findByRole('list', { name: 'Inquiries by weekday' })
    const items = within(week).getAllByRole('listitem')
    expect(items.map((item) => item.getAttribute('aria-label'))).toEqual([
      'Mon: 2 inquiries', 'Tue: 0 inquiries', 'Wed: 5 inquiries', 'Thu: 0 inquiries', 'Fri: 0 inquiries', 'Sat: 0 inquiries', 'Sun: 0 inquiries',
    ])
    expect(items[2].querySelector('.vol-bar')).toHaveClass('vol-bar--peak')
    expect(items[0].querySelector('.vol-bar')).not.toHaveClass('vol-bar--peak')
  })

  it('names the column under the pointer on a line below the chart, and falls back to the busiest when the pointer leaves', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    // Never empty: before anyone hovers it already names the busiest day and weekday.
    expect(await screen.findByText('Busiest day: 9 Dec, 5 inquiries')).toBeInTheDocument()
    expect(screen.getByText('Busiest weekday: Wednesday, 5 inquiries')).toBeInTheDocument()

    await user.hover(screen.getByRole('listitem', { name: '7 Dec: 2 inquiries' }))
    expect(screen.getByText('7 Dec: 2 inquiries', { selector: 'p' })).toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: '7 Dec: 2 inquiries' })).toHaveClass('vol-col--active')
    expect(screen.queryByText('Busiest day: 9 Dec, 5 inquiries')).not.toBeInTheDocument()

    await user.hover(screen.getByRole('listitem', { name: '8 Dec: 0 inquiries' })) // an empty day answers too
    expect(screen.getByText('8 Dec: 0 inquiries', { selector: 'p' })).toBeInTheDocument()

    await user.unhover(screen.getByRole('listitem', { name: '8 Dec: 0 inquiries' }))
    expect(screen.getByText('Busiest day: 9 Dec, 5 inquiries')).toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: '8 Dec: 0 inquiries' })).not.toHaveClass('vol-col--active')
  })

  it('reads a tapped column and a weekday the same way', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    await user.click(await screen.findByRole('listitem', { name: '7 Dec: 2 inquiries' }))
    expect(screen.getByText('7 Dec: 2 inquiries', { selector: 'p' })).toBeInTheDocument()

    await user.click(screen.getByRole('listitem', { name: 'Mon: 2 inquiries' }))
    expect(screen.getByText('Monday: 2 inquiries', { selector: 'p' })).toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: 'Mon: 2 inquiries' })).toHaveClass('vol-col--active')
  })

  it('steps through the columns with the arrow keys and Escape returns to the busiest', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    const chart = await screen.findByRole('region', { name: 'Inquiries over time' })
    chart.focus()
    await user.keyboard('{ArrowLeft}') // starts from the busiest (9 Dec) and goes one earlier
    expect(screen.getByText('8 Dec: 0 inquiries', { selector: 'p' })).toBeInTheDocument()
    await user.keyboard('{Home}')
    expect(screen.getByText('7 Dec: 2 inquiries', { selector: 'p' })).toBeInTheDocument()
    await user.keyboard('{ArrowLeft}') // stops at the first column
    expect(screen.getByText('7 Dec: 2 inquiries', { selector: 'p' })).toBeInTheDocument()
    await user.keyboard('{End}')
    expect(screen.getByText('9 Dec: 5 inquiries', { selector: 'p' })).toBeInTheDocument()
    await user.keyboard('{Escape}')
    expect(screen.getByText('Busiest day: 9 Dec, 5 inquiries')).toBeInTheDocument()
  })

  it('numbers every day that has inquiries when few are non-zero, not only the busiest', async () => {
    const at = (i: number) => (i === 3 ? 1 : i === 20 ? 2 : i === 25 ? 4 : 0)
    const buckets = Array.from({ length: 31 }, (_, i) => ({ start: new Date(Date.UTC(2026, 10, 19 + i)).toISOString().slice(0, 10), count: at(i) }))
    mockApi({
      ...signedIn('Owner'),
      [ROUTES.volume]: () => ({ total: 7, granularity: 'Day', buckets, weekdays: [1, 1, 1, 1, 1, 1, 1], previousTotal: null }),
    })

    renderRoute(<InquiryVolumeReport range={31} />)

    const chart = await screen.findByRole('region', { name: 'Inquiries over time' })
    const numbers = [...chart.querySelectorAll('.vol-value')].map((n) => n.textContent)
    expect(numbers).toEqual(['1', '2', '4'])
  })

  it('says so when there were no inquiries', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => ({ total: 0, granularity: 'Day', buckets: [], weekdays: [0, 0, 0, 0, 0, 0, 0], previousTotal: 0 }) })

    renderRoute(<InquiryVolumeReport range={30} />)

    expect(await screen.findByText('No inquiries in this period.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument()
  })

  it('exports the buckets and then the weekday totals', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })
    const user = userEvent.setup()

    renderRoute(<InquiryVolumeReport range={7} />)
    await user.click(await screen.findByRole('button', { name: 'Export CSV' }))

    const [filename, rows] = vi.mocked(downloadCsv).mock.calls[0]
    expect(filename).toBe('inquiry-volume-7-days.csv')
    expect(rows).toEqual([
      ['Period start', 'Inquiries'],
      ['2026-12-07', 2],
      ['2026-12-08', 0],
      ['2026-12-09', 5],
      [],
      ['Weekday', 'Inquiries'],
      ['Mon', 2], ['Tue', 0], ['Wed', 5], ['Thu', 0], ['Fri', 0], ['Sat', 0], ['Sun', 0],
    ])
  })
})
