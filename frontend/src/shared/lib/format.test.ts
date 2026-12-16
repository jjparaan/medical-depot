import { describe, expect, it } from 'vitest'
import { followUpStatus, formatDateOnly, formatDateTime, formatMoney, todayInManila } from './format'

describe('format', () => {
  it('formats money as Philippine pesos with two decimals', () => {
    expect(formatMoney(1234.5)).toMatch(/1,234\.50$/)
    expect(formatMoney(0)).toMatch(/0\.00$/)
  })

  it('formats a calendar date without shifting it across time zones', () => {
    expect(formatDateOnly('2026-12-21')).toBe('Mon, Dec 21')
    expect(formatDateOnly('2026-01-01')).toBe('Thu, Jan 1')
  })

  it('gives today in Manila as yyyy-MM-dd', () => {
    expect(todayInManila()).toMatch(/^\d{4}-\d{2}-\d{2}$/)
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
