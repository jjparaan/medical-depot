import type { NotificationItem } from './types'

const days = (n: number) => `${n} ${n === 1 ? 'day' : 'days'}`

/** The row's sentence, written from the numbers the server sends. */
export function notificationText(item: NotificationItem): string {
  const product = item.productName ?? ''
  const lot = item.lotNumber ?? ''
  const n = item.days ?? 0
  switch (item.kind) {
    case 'new-inquiry':
      return `New inquiry from ${item.customerName ?? ''}`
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

/** Where a row goes: its product's page, or the inquiries list that holds it (there is no single-inquiry page). */
export function notificationLink(item: NotificationItem): string {
  if (item.kind === 'new-inquiry') return '/admin/inquiries?status=New'
  if (item.kind === 'follow-up') return '/admin/inquiries?followUp=due'
  return `/admin/products/${item.productId ?? ''}`
}
