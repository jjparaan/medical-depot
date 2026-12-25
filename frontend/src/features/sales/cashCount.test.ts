import { describe, expect, it } from 'vitest'
import { cashCountInput, checkCashCount, countedTotal, differenceLabel, emptyCashCountFields, resultSentence } from './cashCount'

const fields = (patch: Partial<ReturnType<typeof emptyCashCountFields>> = {}) => ({ ...emptyCashCountFields(1000), ...patch })

describe('differenceLabel', () => {
  it.each([
    [-20, 'Short ₱20.00', 'Short by ₱20.00'],
    [20.5, 'Over ₱20.50', 'Over by ₱20.50'],
    [0, 'Matches', 'The count matches'],
  ])('names a difference of %d', (difference, label, sentence) => {
    expect(differenceLabel(difference)).toBe(label)
    expect(resultSentence(difference)).toBe(sentence)
  })
})

describe('countedTotal', () => {
  it('adds up the bills and coins, blanks counting as 0', () => {
    expect(countedTotal(fields())).toBe(0)
    expect(countedTotal(fields({ bills1000: '2', bills20: '3', coins: '0.10' }))).toBe(2060.1)
  })

  it('says nothing while a bill or the coins cannot be read', () => {
    expect(countedTotal(fields({ bills500: '1.5' }))).toBeNull()
    expect(countedTotal(fields({ bills500: '10000' }))).toBeNull()
    expect(countedTotal(fields({ coins: '1.234' }))).toBeNull()
  })
})

describe('checkCashCount', () => {
  it('asks for the starting cash, and for the reason only when cash was taken out', () => {
    expect(checkCashCount(fields())).toEqual({})
    expect(checkCashCount(fields({ startingCash: ' ' }))).toEqual({ startingCash: ['Enter the starting cash.'] })
    expect(checkCashCount(fields({ cashOut: '0' }))).toEqual({})
    expect(checkCashCount(fields({ cashOut: '50', cashOutReason: '  ' }))).toEqual({ cashOutReason: ['Say what the cash was for.'] })
  })

  it('takes commas and a peso sign in the amounts', () => {
    const typed = fields({ coins: '₱1,000.50', startingCash: '1,000', cashOut: '₱ 2,500', cashOutReason: 'Ice' })

    expect(checkCashCount(typed)).toEqual({})
    expect(countedTotal(typed)).toBe(1000.5)
    expect(cashCountInput(typed, '2026-12-25', null)).toMatchObject({ coins: 1000.5, startingCash: 1000, cashOut: 2500 })
  })

  it.each(['1,00', '10,00.5', '0,500', '1,000,00', '₱'])('refuses %j as an amount', (typed) => {
    expect(Object.keys(checkCashCount(fields({ coins: typed, startingCash: typed, cashOut: typed })))).toEqual([
      'coins',
      'startingCash',
      'cashOut',
    ])
  })

  it('refuses what is not a count or an amount', () => {
    const amount = ['Enter an amount of 0 or more, with at most two decimals.']
    expect(checkCashCount(fields({ bills100: '-1', coins: 'x', startingCash: '10000000', cashOut: '1.234' }))).toEqual({
      bills100: ['Enter a whole number from 0 to 9,999.'],
      coins: amount,
      startingCash: amount,
      cashOut: amount,
    })
  })
})
