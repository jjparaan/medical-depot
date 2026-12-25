import type { DiscountType, PaymentMethod, SaleSource } from './types'

export const sourceLabels: Record<SaleSource, string> = {
  WalkIn: 'Walk-in',
  Phone: 'Phone',
  Chat: 'Chat',
  Other: 'Other',
  Inquiry: 'Inquiry',
}

export const discountLabels: Record<DiscountType, string> = { Senior: 'Senior citizen', Pwd: 'PWD' }

export const customerLabel = (name: string | null): string => name ?? 'Walk-in customer'

/** In the order the methods are offered. */
export const paymentLabels: Record<PaymentMethod, string> = {
  Cash: 'Cash',
  GCash: 'GCash',
  Maya: 'Maya',
  Card: 'Card',
  BankTransfer: 'Bank transfer',
  Other: 'Other',
}

export const paymentLabel = (method: PaymentMethod | null): string => (method ? paymentLabels[method] : 'Not recorded')
