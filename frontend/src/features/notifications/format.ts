import type { NotificationItem } from './types'

const days = (n: number) => `${n} ${n === 1 ? 'day' : 'days'}`

/** The row's sentence, written from the numbers the server sends. */
export function notificationText(item: NotificationItem): string {
  const product = item.productName ?? ''
  const lot = item.lotNumber ?? ''
  const n = item.days ?? 0
  switch (item.kind) {
    case 'batch-expired':
      return `${product}: lot ${lot} expired ${days(n)} ago`
    case 'batch-soon':
      return n === 0 ? `${product}: lot ${lot} expires today` : `${product}: lot ${lot} expires in ${days(n)}`
    case 'low-stock':
      return (item.quantity ?? 0) <= 0
        ? `${product}: out of stock`
        : `${product}: ${item.quantity ?? 0} left (reorder at ${item.reorderLevel ?? 0})`
    case 'follow-up':
      return `Call back ${item.customerName ?? ''}, ${n === 0 ? 'due today' : `${days(n)} overdue`}`
  }
}

/** Where a row goes: its product's page, or the inquiries due for a call (there is no single-inquiry page). */
export function notificationLink(item: NotificationItem): string {
  return item.kind === 'follow-up' ? '/admin/inquiries?followUp=due' : `/admin/products/${item.productId ?? ''}`
}
