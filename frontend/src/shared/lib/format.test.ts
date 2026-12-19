import { afterEach, describe, expect, it, vi } from 'vitest'
import { daysFromTodayInManila, followUpStatus, formatDateOnly, formatDateTime, formatExpiryDate, formatMoney, todayInManila } from './format'

describe('format', () => {
  it('formats money as Philippine pesos with two decimals', () => {
    expect(formatMoney(1234.5)).toMatch(/1,234\.50$/)
    expect(formatMoney(0)).toMatch(/0\.00$/)
  })

  it('formats a calendar date without shifting it across time zones', () => {
    expect(formatDateOnly('2026-12-21')).toBe('Mon, Dec 21')
    expect(formatDateOnly('2026-01-01')).toBe('Thu, Jan 1')
  })

  it('formats an expiry date with its year, without shifting it across time zones', () => {
    expect(formatExpiryDate('2027-01-10')).toBe('Jan 10, 2027')
    expect(formatExpiryDate('2028-01-10')).not.toBe(formatExpiryDate('2027-01-10'))
    expect(formatExpiryDate('2026-12-31')).toBe('Dec 31, 2026')
    expect(formatExpiryDate('2027-01-01')).toBe('Jan 1, 2027')
  })

  describe('Manila calendar day', () => {
    afterEach(() => vi.useRealTimers())

    it('gives today in Manila as yyyy-MM-dd, ahead of UTC late in the day', () => {
      expect(todayInManila()).toMatch(/^\d{4}-\d{2}-\d{2}$/)
      vi.useFakeTimers({ toFake: ['Date'] })
      vi.setSystemTime(new Date('2026-12-16T15:59:00Z')) // 23:59 in Manila
      expect(todayInManila()).toBe('2026-12-16')
      vi.setSystemTime(new Date('2026-12-16T16:00:00Z')) // midnight in Manila
      expect(todayInManila()).toBe('2026-12-17')
      vi.setSystemTime(new Date('2027-01-01T00:30:00Z'))
      expect(todayInManila()).toBe('2027-01-01')
    })

    it('adds and subtracts days across month and year ends', () => {
      vi.useFakeTimers({ toFake: ['Date'] })
      vi.setSystemTime(new Date('2026-12-30T04:00:00Z'))
      expect(daysFromTodayInManila(0)).toBe('2026-12-30')
      expect(daysFromTodayInManila(3)).toBe('2027-01-02')
      expect(daysFromTodayInManila(-30)).toBe('2026-11-30')
      expect(daysFromTodayInManila(365)).toBe('2027-12-30')
    })
  })

  it('classifies a follow-up date against today', () => {
    expect(followUpStatus('2026-12-15', '2026-12-16')).toBe('overdue')
    expect(followUpStatus('2026-12-16', '2026-12-16')).toBe('today')
    expect(followUpStatus('2026-12-17', '2026-12-16')).toBe('later')
  })

  it('formats timestamps', () => {
    expect(formatDateTime('2026-03-05T08:30:00Z')).toMatch(/2026/)
  })
})
