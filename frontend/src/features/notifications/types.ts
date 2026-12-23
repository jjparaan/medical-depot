export type NotificationKind = 'new-inquiry' | 'batch-expired' | 'batch-soon' | 'low-stock' | 'follow-up'

/** What identifies one notification: its kind and the id of its batch, product or inquiry. */
export interface NotificationKey {
  kind: NotificationKind
  subjectId: string
}

/**
 * One notification. The server sends numbers, not sentences (see format.ts). days: since expiry (batch-expired), left
 * (batch-soon) or overdue, 0 = due today (follow-up). quantity: the lot's units (batch kinds) or units on hand (low-stock).
 */
export interface NotificationItem extends NotificationKey {
  read: boolean
  productId: string | null
  productName: string | null
  lotNumber: string | null
  days: number | null
  quantity: number | null
  reorderLevel: number | null
  customerName: string | null
}

/** At most 50 items, unread first; both counts cover every notification, so the badge is always the true unread total. */
export interface Notifications {
  items: NotificationItem[]
  unreadCount: number
  totalCount: number
}
