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
  it('draws one labelled bar per day, scaled to the busiest day, with the count shown', async () => {
    const server = mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    const busiest = await screen.findByRole('listitem', { name: '9 Dec: 5 inquiries' })
    expect(within(busiest).getByText('5')).toBeInTheDocument()
    expect(busiest.querySelector<HTMLElement>('.vol-bar')?.style.width).toBe('100%')
    const quieter = screen.getByRole('listitem', { name: '7 Dec: 2 inquiries' })
    expect(quieter.querySelector<HTMLElement>('.vol-bar')?.style.width).toBe('40%')
    const none = screen.getByRole('listitem', { name: '8 Dec: 0 inquiries' })
    expect(none.querySelector<HTMLElement>('.vol-bar')?.style.width).toBe('0%')
    expect(screen.getByText('7 inquiries in this period.')).toBeInTheDocument()
    expect(server.callsTo(ROUTES.volume)[0].url.searchParams.get('range')).toBe('7')
  })

  it('labels weekly buckets by the week they start and says "1 inquiry" in the singular', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => weeklyVolumeData() })

    renderRoute(<InquiryVolumeReport range={90} />)

    expect(await screen.findByRole('listitem', { name: 'Week of 30 Nov: 1 inquiry' })).toBeInTheDocument()
    expect(screen.getByRole('listitem', { name: 'Week of 7 Dec: 3 inquiries' })).toBeInTheDocument()
  })

  it('shows the weekday totals, Monday first', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => volumeData() })

    renderRoute(<InquiryVolumeReport range={7} />)

    const table = await screen.findByRole('table', { name: 'Inquiries by weekday' })
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'])
    expect(within(table).getAllByRole('cell').map((c) => c.textContent)).toEqual(['2', '0', '5', '0', '0', '0', '0'])
  })

  it('says so when there were no inquiries', async () => {
    mockApi({ ...signedIn('Owner'), [ROUTES.volume]: () => ({ total: 0, granularity: 'Day', buckets: [], weekdays: [0, 0, 0, 0, 0, 0, 0] }) })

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
