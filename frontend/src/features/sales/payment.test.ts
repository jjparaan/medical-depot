import { describe, expect, it } from 'vitest'
import { paymentLabel } from './labels'
import { changeDue, checkPayment, emptyPaymentForm, paymentClaim } from './payment'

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
  ])('gives the change for %s received on %d', (received, total, change) => {
    expect(changeDue(received, total)).toBe(change)
  })

  it('names each method, and says when none was recorded', () => {
    expect(paymentLabel('BankTransfer')).toBe('Bank transfer')
    expect(paymentLabel(null)).toBe('Not recorded')
  })
})
