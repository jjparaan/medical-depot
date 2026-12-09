import type { BucketSize, RangeValue } from './types'

export const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']

export const rangeLabel = (range: RangeValue): string =>
  range === 'all' ? 'All time' : range === 1 ? '1 day' : `${range} days`

/** For file names: "30-days" or "all-time". */
export const rangeSlug = (range: RangeValue): string => (range === 'all' ? 'all-time' : `${range}-days`)

export const countLabel = (count: number, one: string, many: string): string => `${count} ${count === 1 ? one : many}`

// The bucket start is a calendar date, not an instant: format it in UTC so the viewer's time zone cannot move it a day.
const dayMonth = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', timeZone: 'UTC' })

export function formatBucketLabel(start: string, size: BucketSize): string {
  const label = dayMonth.format(new Date(`${start}T00:00:00Z`))
  return size === 'Week' ? `Week of ${label}` : label
}

export function formatAge(hours: number): string {
  if (hours < 1) return 'under 1 hour'
  if (hours < 24) return countLabel(hours, 'hour', 'hours')
  return countLabel(Math.floor(hours / 24), 'day', 'days')
}

/** How a product's inquiries compare with the period before. Words, so colour is never the only signal. */
export function changeText(current: number, previous: number | null): string {
  if (previous === null) return '—'
  if (previous === 0) return 'New'
  if (current > previous) return `Up from ${previous}`
  if (current < previous) return `Down from ${previous}`
  return `Same as before (${previous})`
}

const PHILIPPINE_OFFSET_MS = 8 * 60 * 60 * 1000
const pad2 = (n: number): string => String(n).padStart(2, '0')

/** An instant as Philippine time (fixed UTC+08:00), "yyyy-MM-dd HH:mm" in 24 hours, whatever the viewer's time zone. */
export function formatPhilippineDateTime(iso: string): string {
  const shifted = new Date(new Date(iso).getTime() + PHILIPPINE_OFFSET_MS)
  const date = `${shifted.getUTCFullYear()}-${pad2(shifted.getUTCMonth() + 1)}-${pad2(shifted.getUTCDate())}`
  return `${date} ${pad2(shifted.getUTCHours())}:${pad2(shifted.getUTCMinutes())}`
}
