import { describe, expect, it } from 'vitest'
import { formatDateTime, formatMoney } from './format'

describe('format', () => {
  it('formats money as Philippine pesos with two decimals', () => {
    expect(formatMoney(1234.5)).toMatch(/1,234\.50$/)
    expect(formatMoney(0)).toMatch(/0\.00$/)
  })

  it('formats timestamps', () => {
    expect(formatDateTime('2026-03-05T08:30:00Z')).toMatch(/2026/)
  })
})
