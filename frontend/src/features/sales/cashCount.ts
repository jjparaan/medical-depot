import { parseMoney } from './amounts'
import type { CashCount, CashCountInput } from './types'
import { formatMoney } from '@/shared/lib/format'

/** The bills counted one by one, largest first; coins are one amount. */
export const bills = [
  { key: 'bills1000', value: 1000 },
  { key: 'bills500', value: 500 },
  { key: 'bills200', value: 200 },
  { key: 'bills100', value: 100 },
  { key: 'bills50', value: 50 },
  { key: 'bills20', value: 20 },
] as const

export type BillKey = (typeof bills)[number]['key']

/** The form's fields as typed: a half-written number must stay on screen. */
export type CashCountFields = Record<BillKey | 'coins' | 'startingCash' | 'cashOut' | 'cashOutReason', string>

/** The server's names of the fields, in the order they are on the page. */
export const cashCountKeys = [...bills.map((bill) => bill.key), 'coins', 'startingCash', 'cashOut', 'cashOutReason']

export const MAX_REASON_LENGTH = 200
const MAX_BILLS = 9999
const MAX_AMOUNT = 9_999_999.99
const BILLS_MESSAGE = 'Enter a whole number from 0 to 9,999.'
const AMOUNT_MESSAGE = 'Enter an amount of 0 or more, with at most two decimals.'

/** What a box may hold while it is being typed in: digits for a number of bills, an amount possibly half-written for money. */
const typing = { numeric: /^\d*$/, decimal: /^₱?[\d,]*(\.\d{0,2})?$/ }

/**
 * The text a number box takes over, or null when it has a character that does not belong there. Refused as a whole, not
 * cleaned: a pasted "1.5" without its dot would be 15 bills.
 */
export function typedNumber(kind: keyof typeof typing, text: string): string | null {
  const typed = text.trim()
  return typing[kind].test(typed) ? typed : null
}

/** Blank is 0; null when what was typed cannot be read. */
export function readBills(text: string): number | null {
  const typed = text.trim()
  if (!typed) return 0
  return /^\d+$/.test(typed) && Number(typed) <= MAX_BILLS ? Number(typed) : null
}

/** As `readBills`, for an amount of money. */
export function readAmount(text: string): number | null {
  if (!text.trim()) return 0
  const amount = parseMoney(text)
  return amount !== null && amount <= MAX_AMOUNT ? amount : null
}

export function emptyCashCountFields(startingCash: number): CashCountFields {
  return {
    bills1000: '', bills500: '', bills200: '', bills100: '', bills50: '', bills20: '',
    coins: '', startingCash: startingCash.toFixed(2), cashOut: '', cashOutReason: '',
  }
}

/** The saved count as the form's fields, for counting again. */
export function savedCashCountFields(count: CashCount): CashCountFields {
  return {
    bills1000: String(count.bills1000),
    bills500: String(count.bills500),
    bills200: String(count.bills200),
    bills100: String(count.bills100),
    bills50: String(count.bills50),
    bills20: String(count.bills20),
    coins: count.coins.toFixed(2),
    startingCash: count.startingCash.toFixed(2),
    cashOut: count.cashOut ? count.cashOut.toFixed(2) : '',
    cashOutReason: count.cashOutReason ?? '',
  }
}

/** The bills and coins added up, or null while one cannot be read: a part of the total would look like the count. */
export function countedTotal(fields: CashCountFields): number | null {
  let total = readAmount(fields.coins)
  for (const { key, value } of bills) {
    const quantity = readBills(fields[key])
    total = total === null || quantity === null ? null : total + quantity * value
  }
  return total === null ? null : Math.round(total * 100) / 100
}

/** What the form can tell before asking the server. */
export function checkCashCount(fields: CashCountFields): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  for (const { key } of bills) if (readBills(fields[key]) === null) errors[key] = [BILLS_MESSAGE]
  if (readAmount(fields.coins) === null) errors.coins = [AMOUNT_MESSAGE]
  if (!fields.startingCash.trim()) errors.startingCash = ['Enter the starting cash.']
  else if (readAmount(fields.startingCash) === null) errors.startingCash = [AMOUNT_MESSAGE]
  const cashOut = readAmount(fields.cashOut)
  if (cashOut === null) errors.cashOut = [AMOUNT_MESSAGE]
  else if (cashOut > 0 && !fields.cashOutReason.trim()) errors.cashOutReason = ['Say what the cash was for.']
  return errors
}

/** What is sent, once `checkCashCount` found nothing wrong. */
export function cashCountInput(fields: CashCountFields, date: string, replaces: number | null): CashCountInput {
  const cashOut = readAmount(fields.cashOut)!
  return {
    date,
    replaces,
    bills1000: readBills(fields.bills1000)!,
    bills500: readBills(fields.bills500)!,
    bills200: readBills(fields.bills200)!,
    bills100: readBills(fields.bills100)!,
    bills50: readBills(fields.bills50)!,
    bills20: readBills(fields.bills20)!,
    coins: readAmount(fields.coins)!,
    startingCash: readAmount(fields.startingCash)!,
    cashOut,
    cashOutReason: cashOut > 0 ? fields.cashOutReason.trim() : null,
  }
}

/** The short form, for a table. */
export const differenceLabel = (difference: number): string =>
  difference < 0 ? `Short ${formatMoney(-difference)}` : difference > 0 ? `Over ${formatMoney(difference)}` : 'Matches'

/** The result in words, so that it never rests on colour alone. */
export const resultSentence = (difference: number): string =>
  difference < 0
    ? `Short by ${formatMoney(-difference)}`
    : difference > 0
      ? `Over by ${formatMoney(difference)}`
      : 'The count matches'
