import { describe, expect, it } from 'vitest'
import { changeText, countLabel, formatAge, formatBucketLabel, formatPhilippineDateTime, rangeLabel, rangeSlug } from './format'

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
