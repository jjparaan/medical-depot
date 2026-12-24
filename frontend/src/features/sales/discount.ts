import { useQuery } from '@tanstack/react-query'
import { salesApi } from './api'
import { formatMoney } from '@/shared/lib/format'
import type { Discount, DiscountType, Sale } from './types'

/** The senior citizen / PWD sum of one line, as the server does it; in centavos, so no float drift. */
export function applyDiscount(gross: number, vatRegistered: boolean) {
  const grossC = Math.round(gross * 100)
  const baseC = vatRegistered ? Math.round((grossC * 100) / 112) : grossC
  const discountC = Math.round((baseC * 20) / 100)
  return { vatRemoved: (grossC - baseC) / 100, discount: discountC / 100, net: (baseC - discountC) / 100 }
}

export interface Amounts {
  gross: number
  vatRemoved: number
  discount: number
  net: number
}

/** One line as the form previews it: charged in full unless a discount is chosen and the product gets it. */
export function previewLine(gross: number, discounted: boolean, vatRegistered: boolean | null | undefined): Amounts {
  if (!discounted || vatRegistered == null) return { gross, vatRemoved: 0, discount: 0, net: gross }
  return { gross, ...applyDiscount(gross, vatRegistered) }
}

export function sumAmounts(lines: Amounts[]): Amounts {
  const sum = (key: keyof Amounts) => lines.reduce((total, line) => total + Math.round(line[key] * 100), 0) / 100
  return { gross: sum('gross'), vatRemoved: sum('vatRemoved'), discount: sum('discount'), net: sum('net') }
}

/** What a recorded sale came to before the discount. */
export const saleAmounts = (sale: Sale): Amounts => ({
  gross: (Math.round(sale.total * 100) + Math.round(sale.vatRemoved * 100) + Math.round(sale.discountAmount * 100)) / 100,
  vatRemoved: sale.vatRemoved,
  discount: sale.discountAmount,
  net: sale.total,
})

/**
 * What to warn when the sale was stored at another amount than the one previewed, and so collected: the server goes by
 * the eligibility and VAT answer of now, the preview by what the form read earlier. Null when they agree.
 */
export function amountChangedWarning(sale: Sale, previewed: number): string | null {
  if (Math.round(sale.total * 100) === Math.round(previewed * 100)) return null
  return `Sale recorded, but the amount to pay is ${formatMoney(sale.total)}, not ${formatMoney(previewed)}: the discount settings changed.`
}

export const NOTHING_ELIGIBLE_MESSAGE = 'None of these products gets the discount.'
export const MARKED_DOWN_MESSAGE = 'This price is already marked down. Give the larger of the two discounts, not both.'
export const VAT_UNANSWERED_MESSAGE = 'Set whether the store is VAT-registered in System Config first.'

/** The discount part of both sale forms, as typed. */
export interface DiscountForm {
  type: DiscountType | ''
  /** Null until it is edited: it then follows the customer name. */
  name: string | null
  idNumber: string
  invoiceNumber: string
}

export const emptyDiscountForm: DiscountForm = { type: '', name: null, idNumber: '', invoiceNumber: '' }

export const discountErrorKeys = ['discount.type', 'discount.name', 'discount.idNumber', 'invoiceNumber']

/** What is sent with the sale: nothing for what was left empty. */
export function discountClaim(form: DiscountForm, customerName: string): { discount?: Discount; invoiceNumber?: string } {
  const invoiceNumber = form.invoiceNumber.trim()
  return {
    ...(form.type && {
      discount: { type: form.type, name: (form.name ?? customerName).trim(), idNumber: form.idNumber.trim() },
    }),
    ...(invoiceNumber && { invoiceNumber }),
  }
}

/** What the form can tell before asking the server. */
export function checkDiscount(form: DiscountForm, customerName: string): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  const { discount } = discountClaim(form, customerName)
  if (discount && !discount.name) errors['discount.name'] = ['Enter the name on the ID.']
  if (discount && !discount.idNumber) errors['discount.idNumber'] = ['Enter the ID number.']
  return errors
}

export const storeInfoQuery = {
  queryKey: ['admin', 'sales', 'store-info'],
  queryFn: salesApi.storeInfo,
  // Another screen (System Config) changes it, so it is read afresh each time.
  staleTime: 0,
}

export const useStoreInfo = () => useQuery(storeInfoQuery)
