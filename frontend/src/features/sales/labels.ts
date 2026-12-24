import type { DiscountType, SaleSource } from './types'

export const sourceLabels: Record<SaleSource, string> = {
  WalkIn: 'Walk-in',
  Phone: 'Phone',
  Chat: 'Chat',
  Other: 'Other',
  Inquiry: 'Inquiry',
}

export const discountLabels: Record<DiscountType, string> = { Senior: 'Senior citizen', Pwd: 'PWD' }

export const customerLabel = (name: string | null): string => name ?? 'Walk-in customer'
