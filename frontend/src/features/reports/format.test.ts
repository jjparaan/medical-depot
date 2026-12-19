import { describe, expect, it } from 'vitest'
import { averagePerBucket, changeText, countLabel, formatAge, formatBucketLabel, formatPhilippineDateTime, rangeLabel, rangeSlug, volumeHeadline } from './format'
import type { InquiryVolume } from './types'

describe('range labels', () => {
  it('says days or all time', () => {
    expect(rangeLabel(30)).toBe('30 days')
    expect(rangeLabel(1)).toBe('1 day')
    expect(rangeLabel('all')).toBe('All time')
    expect(rangeSlug(30)).toBe('30-days')
    expect(rangeSlug('all')).toBe('all-time')
  })
})

describe('countLabel', () => {
  it('uses the singular for exactly one', () => {
    expect(countLabel(1, 'inquiry', 'inquiries')).toBe('1 inquiry')
    expect(countLabel(0, 'inquiry', 'inquiries')).toBe('0 inquiries')
    expect(countLabel(5, 'inquiry', 'inquiries')).toBe('5 inquiries')
  })
})

describe('formatBucketLabel', () => {
  it("shows day and month without shifting the date by the viewer's time zone", () => {
    expect(formatBucketLabel('2026-12-07', 'Day')).toBe('7 Dec')
    expect(formatBucketLabel('2026-11-12', 'Day')).toBe('12 Nov')
    expect(formatBucketLabel('2026-12-07', 'Week')).toBe('Week of 7 Dec')
  })
})

describe('formatAge', () => {
  it.each([
    [0, 'under 1 hour'],
    [1, '1 hour'],
    [5, '5 hours'],
    [23, '23 hours'],
    [24, '1 day'],
    [50, '2 days'],
    [720, '30 days'],
  ])('%i hours is %s', (hours, text) => {
    expect(formatAge(hours)).toBe(text)
  })
})

describe('changeText', () => {
  it('compares with the previous period in words, so colour is never the only signal', () => {
    expect(changeText(12, 8)).toBe('Up from 8')
    expect(changeText(9, 12)).toBe('Down from 12')
    expect(changeText(4, 0)).toBe('New')
    expect(changeText(3, 3)).toBe('Same as before (3)')
    expect(changeText(3, null)).toBe('—')
  })
})

describe('formatPhilippineDateTime', () => {
  it('shows the instant in Philippine time (UTC+08:00) as yyyy-MM-dd HH:mm', () => {
    expect(formatPhilippineDateTime('2026-11-20T02:00:00Z')).toBe('2026-11-20 10:00')
    expect(formatPhilippineDateTime('2026-12-08T03:05:00+00:00')).toBe('2026-12-08 11:05')
  })

  it('moves to the next day when the shift crosses midnight', () => {
    expect(formatPhilippineDateTime('2026-12-08T16:30:00+00:00')).toBe('2026-12-09 00:30')
    expect(formatPhilippineDateTime('2026-12-31T16:00:00Z')).toBe('2027-01-01 00:00')
  })
})

describe('volumeHeadline', () => {
  const days = (counts: number[]) => counts.map((count, i) => ({ start: `2026-12-${String(i + 1).padStart(2, '0')}`, count }))
  const volume = (counts: number[], previousTotal: number | null, granularity: 'Day' | 'Week' = 'Day'): InquiryVolume => ({
    total: counts.reduce((a, b) => a + b, 0),
    granularity,
    buckets: days(counts),
    weekdays: [0, 0, 0, 0, 0, 0, 0],
    previousTotal,
  })

  it('compares with the period before in words', () => {
    expect(volumeHeadline(volume([1, 2, 1], 1), 3)).toBe('4 inquiries in the last 3 days, up from 1 in the period before.')
    expect(volumeHeadline(volume([1, 0, 0], 5), 3)).toBe('1 inquiry in the last 3 days, down from 5 in the period before.')
    expect(volumeHeadline(volume([1, 1, 1], 3), 3)).toBe('3 inquiries in the last 3 days, the same as the period before (3).')
  })

  it('has no comparison for all time and says "the last day" for one day', () => {
    expect(volumeHeadline(volume([2, 1], null), 'all')).toBe('3 inquiries in total.')
    expect(volumeHeadline(volume([2], 0), 1)).toBe('2 inquiries in the last day, up from 0 in the period before.')
  })

  it('adds that all of them are recent only for a longer series whose activity is in its second half', () => {
    const lateWeek = [0, 0, 0, 0, 0, 1, 1, 1]
    expect(volumeHeadline(volume(lateWeek, 2), 8)).toContain('All of them came in the last 3 days.')
    expect(volumeHeadline(volume(lateWeek, 2, 'Week'), 8)).toContain('All of them came in the last 3 weeks.')
    expect(volumeHeadline(volume([1, 1, 1, 0, 0, 0, 0, 0], 2), 8)).not.toContain('All of them')
    expect(volumeHeadline(volume([1, 1, 1, 1, 0, 0, 0, 1], 2), 8)).not.toContain('All of them')
    expect(volumeHeadline(volume([0, 0, 0, 1, 1], 2), 5)).not.toContain('All of them') // fewer than 7 columns
  })
})

describe('averagePerBucket', () => {
  it('gives one decimal below ten and whole numbers from ten', () => {
    expect(averagePerBucket(7, 3)).toBe('2.3')
    expect(averagePerBucket(5, 31)).toBe('0.2')
    expect(averagePerBucket(3, 1)).toBe('3')
    expect(averagePerBucket(125, 10)).toBe('13')
    expect(averagePerBucket(0, 0)).toBe('0')
  })
})
