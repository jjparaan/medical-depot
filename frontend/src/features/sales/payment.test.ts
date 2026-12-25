import { describe, expect, it } from 'vitest'
import { paymentLabel } from './labels'
import { changeDue, checkPayment, emptyPaymentForm, paymentClaim, receivedHint } from './payment'

describe('payment', () => {
  it('asks how it was paid until a method is chosen', () => {
    expect(checkPayment(emptyPaymentForm)).toEqual({ paymentMethod: ['Choose how it was paid.'] })
    expect(checkPayment({ ...emptyPaymentForm, method: 'Cash' })).toEqual({})
  })

  it('sends the method and the trimmed reference, never the cash received', () => {
    expect(paymentClaim({ method: 'GCash', reference: ' 123 ', received: '500' })).toStrictEqual({
      paymentMethod: 'GCash',
      paymentReference: '123',
    })
    expect(paymentClaim({ method: 'Maya', reference: '   ', received: '' })).toStrictEqual({ paymentMethod: 'Maya' })
    expect(paymentClaim({ method: 'Cash', reference: '123', received: '500' })).toStrictEqual({ paymentMethod: 'Cash' })
  })

  it.each([
    ['500', 350, 150],
    ['100.30', 100.1, 0.2],
    ['350', 350, 0],
    ['300', 350, 'short'],
    ['', 350, null],
    ['1.234', 350, null],
    ['1,000', 350, 650],
    ['1,000.50', 350, 650.5],
    ['₱500', 350, 150],
    [' ₱ 1,500 ', 350, 1150],
    ['1,00', 350, null],
    ['500', null, null],
  ])('gives the change for %s received on %d', (received, total, change) => {
    expect(changeDue(received, total)).toBe(change)
  })

  it.each(['', '  ', '500', '1,000.50', '₱20'])('says nothing about %j as cash received', (received) => {
    expect(receivedHint(received)).toBeUndefined()
  })

  it.each(['abc', '1,00', '10,00.5', '-5', '1.234', '₱', 'P500'])('asks for an amount when %j was typed', (received) => {
    expect(receivedHint(received)).toBe('Enter an amount.')
  })

  it('names each method, and says when none was recorded', () => {
    expect(paymentLabel('BankTransfer')).toBe('Bank transfer')
    expect(paymentLabel(null)).toBe('Not recorded')
  })
})
