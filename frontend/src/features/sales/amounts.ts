/** The highest quantity of one sale line. */
export const MAX_QUANTITY = 999
export const PRICE_MESSAGE = 'Enter a price of 0 or more with at most 2 decimals.'

/** Fields keep what was typed as text, so a half-typed value stays on screen; these read it, or say null when it is not valid. */
export const parseQuantity = (text: string): number | null =>
  /^\d+$/.test(text.trim()) && Number(text) <= MAX_QUANTITY ? Number(text) : null
export const parsePrice = (text: string): number | null => (/^\d+(\.\d{1,2})?$/.test(text.trim()) ? Number(text) : null)

/** Quantity times price rounded to the centavo, so a sum of lines never drifts by a float error. */
export const lineTotal = (quantity: number, unitPrice: number): number => Math.round(quantity * unitPrice * 100) / 100
