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
const manilaToday = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Manila' })

/** A yyyy-MM-dd calendar date as e.g. "Mon, Dec 21". */
export const formatDateOnly = (isoDate: string): string => dateOnly.format(new Date(`${isoDate}T00:00:00Z`))

/** Today's calendar day in the Philippines as yyyy-MM-dd, whatever the viewer's own time zone is. */
export const todayInManila = (): string => manilaToday.format(new Date())

/** Where a follow-up date stands against today (both yyyy-MM-dd, so plain string comparison orders them). */
export function followUpStatus(followUpOn: string, today: string): 'overdue' | 'today' | 'later' {
  if (followUpOn < today) return 'overdue'
  return followUpOn === today ? 'today' : 'later'
}
