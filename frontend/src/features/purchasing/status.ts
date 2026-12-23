import type { PurchaseOrderStatus } from './types'

export const statusLabels: Record<PurchaseOrderStatus, string> = {
  Draft: 'Draft',
  Ordered: 'Ordered',
  PartlyReceived: 'Partly received',
  Received: 'Received',
  Cancelled: 'Cancelled',
}

const badges: Record<PurchaseOrderStatus, string> = {
  Draft: 'badge',
  Ordered: 'badge badge--warn',
  PartlyReceived: 'badge badge--warn',
  Received: 'badge badge--good',
  Cancelled: 'badge badge--bad',
}

/** The words and colour of an order's status badge. */
export const statusBadge = (status: PurchaseOrderStatus, closedShort: boolean) => ({
  label: status === 'Received' && closedShort ? 'Received (short)' : statusLabels[status],
  className: badges[status],
})
