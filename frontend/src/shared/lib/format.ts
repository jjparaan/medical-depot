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

// A calendar date with no time of day (yyyy-MM-dd). Read as UTC and formatted as UTC so it never shifts a day.
const dateOnly = new Intl.DateTimeFormat('en-US', { weekday: 'short', month: 'short', day: 'numeric', timeZone: 'UTC' })
const expiryDate = new Intl.DateTimeFormat('en-US', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
const manilaToday = new Intl.DateTimeFormat('en-US', { timeZone: 'Asia/Manila', year: 'numeric', month: '2-digit', day: '2-digit' })

/** A yyyy-MM-dd calendar date as e.g. "Mon, Dec 21". */
export const formatDateOnly = (isoDate: string): string => dateOnly.format(new Date(`${isoDate}T00:00:00Z`))

/** A yyyy-MM-dd calendar date with its year, e.g. "Dec 21, 2026"; for expiry dates, which can be years away. */
export const formatExpiryDate = (isoDate: string): string => expiryDate.format(new Date(`${isoDate}T00:00:00Z`))

/** Today's calendar day in the Philippines as yyyy-MM-dd, whatever the viewer's own time zone is. */
export function todayInManila(): string {
  const parts = manilaToday.formatToParts(new Date())
  const part = (type: 'year' | 'month' | 'day') => parts.find((p) => p.type === type)?.value ?? ''
  return `${part('year')}-${part('month')}-${part('day')}`
}

/** The calendar day `days` after today in the Philippines as yyyy-MM-dd (negative for days before). */
export function daysFromTodayInManila(days: number): string {
  const [year, month, day] = todayInManila().split('-').map(Number)
  return new Date(Date.UTC(year, month - 1, day + days)).toISOString().slice(0, 10)
}

/** Where a follow-up date stands against today (both yyyy-MM-dd, so plain string comparison orders them). */
export function followUpStatus(followUpOn: string, today: string): 'overdue' | 'today' | 'later' {
  if (followUpOn < today) return 'overdue'
  return followUpOn === today ? 'today' : 'later'
}
