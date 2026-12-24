import type { BucketSize, InquiryVolume, RangeValue } from './types'

export const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']
export const FULL_WEEKDAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']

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

/**
 * The one-sentence reading of the Inquiry volume report: how many, over what period, whether that is up or down on the period
 * before, and (when everything came lately) that it is all recent. Plain words, so it reads without the chart.
 */
export function volumeHeadline(volume: InquiryVolume, range: RangeValue): string {
  const { total, previousTotal, granularity, buckets } = volume
  const noun = countLabel(total, 'inquiry', 'inquiries')
  const period = range === 'all' ? 'in total' : range === 1 ? 'in the last day' : `in the last ${range} days`
  let sentence = `${noun} ${period}`
  if (previousTotal !== null) {
    sentence +=
      total > previousTotal ? `, up from ${previousTotal} in the period before`
      : total < previousTotal ? `, down from ${previousTotal} in the period before`
      : `, the same as the period before (${previousTotal})`
  }
  sentence += '.'

  // Everything in the last few buckets of a longer series: say so, since the long empty stretch before it is easy to misread.
  const firstActive = buckets.findIndex((bucket) => bucket.count > 0)
  const recent = buckets.length - firstActive
  if (total > 1 && firstActive > 0 && buckets.length >= 7 && recent * 2 <= buckets.length) {
    const unit = granularity === 'Day' ? 'days' : 'weeks'
    sentence += ` All of them came in the last ${recent} ${unit}.`
  }
  return sentence
}

/** Average per bucket, to one decimal place at most ("0.2", "3", "12"). */
export function averagePerBucket(total: number, buckets: number): string {
  if (buckets === 0) return '0'
  const average = total / buckets
  return String(average >= 10 ? Math.round(average) : Math.round(average * 10) / 10)
}

/** Whether the text is a real calendar day written yyyy-MM-dd (so not "2026-02-30"). */
export function isDay(text: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(text)) return false
  const date = new Date(`${text}T00:00:00Z`)
  return !Number.isNaN(date.getTime()) && date.toISOString().startsWith(text)
}
