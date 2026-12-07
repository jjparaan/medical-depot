const money = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP' })
const dateTime = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' })

// Date and time in the viewer's own locale and time zone, e.g. "4 Dec 2026, 3:45 PM" for en-PH.
const localDateTime = new Intl.DateTimeFormat(undefined, {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
})

export const formatMoney = (value: number): string => money.format(value)
export const formatDateTime = (iso: string): string => dateTime.format(new Date(iso))
export const formatLocalDateTime = (iso: string): string => localDateTime.format(new Date(iso))
