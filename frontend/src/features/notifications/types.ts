/** A group is null when the signed-in user may not see it. */
export interface Notifications {
  expired: number | null
  expiringSoon: number | null
  lowStock: number | null
  followUpsDue: number | null
  expiryAlertDays: number
}
