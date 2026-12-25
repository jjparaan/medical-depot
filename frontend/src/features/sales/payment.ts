import { parseMoney } from './amounts'
import type { PaymentClaim, PaymentMethod } from './types'

/** What the form holds; nothing is chosen until the person chooses. */
export interface PaymentForm {
  method: PaymentMethod | ''
  reference: string
  received: string
}

export const emptyPaymentForm: PaymentForm = { method: '', reference: '', received: '' }
export const PAYMENT_MISSING_MESSAGE = 'Choose how it was paid.'
export const paymentErrorKeys = ['paymentMethod', 'paymentReference']

export const checkPayment = (form: PaymentForm): Record<string, string[]> =>
  form.method ? {} : { paymentMethod: [PAYMENT_MISSING_MESSAGE] }

/** What is sent. Cash received stays on the screen, and cash has no reference. */
export const paymentClaim = (form: PaymentForm): PaymentClaim => ({
  paymentMethod: form.method as PaymentMethod,
  ...(form.method !== 'Cash' && form.reference.trim() ? { paymentReference: form.reference.trim() } : {}),
})

/** Said under Cash received when what was typed cannot be read; it never stops the sale. */
export const receivedHint = (received: string): string | undefined =>
  received.trim() && parseMoney(received) === null ? 'Enter an amount.' : undefined

/**
 * The change to give back in pesos, 'short' when too little was received, null while there is nothing to say.
 * `total` is null while it cannot be worked out: change on a part of it would be too much to give back.
 */
export function changeDue(received: string, total: number | null): number | 'short' | null {
  const amount = parseMoney(received)
  if (amount === null || total === null) return null
  const change = Math.round((amount - total) * 100) / 100
  return change < 0 ? 'short' : change
}
