const money = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP' })
const dateTime = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' })

export const formatMoney = (value: number): string => money.format(value)
export const formatDateTime = (iso: string): string => dateTime.format(new Date(iso))
