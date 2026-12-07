import { ContactLinks } from './contacts'
import { InquiryRow } from './InquiryRow'
import type { InquiryCustomer, InquiryStatus } from './types'
import { formatDateTime } from '@/shared/lib/format'

interface Props {
  customer: InquiryCustomer
  expanded: boolean
  disabled: boolean
  onToggle: () => void
  onChangeStatus: (id: string, to: InquiryStatus) => void
  onMarkAllContacted: (ids: string[]) => void
}

export function CustomerCard({ customer, expanded, disabled, onToggle, onChangeStatus, onMarkAllContacted }: Props) {
  const name = customer.customerName
  // Only the visible (filtered) inquiries are touched by the bulk action; the header counts cover the whole history.
  const newIds = customer.inquiries.filter((inquiry) => inquiry.status === 'New').map((inquiry) => inquiry.id)
  const panelId = `customer-${customer.key}`

  return (
    <li className="card stack customer-card">
      <div className="row row--between">
        <strong>{name}</strong>
        <span className="muted">{formatDateTime(customer.latestAt)}</span>
      </div>
      <ContactLinks phones={customer.phones} emails={customer.emails} />
      <div className="row">
        <span>{customer.totalInquiries} {customer.totalInquiries === 1 ? 'inquiry' : 'inquiries'}</span>
        {customer.newCount > 0 && <span className="badge badge--rx">{customer.newCount} new</span>}
        {customer.contactedCount > 0 && <span className="badge">{customer.contactedCount} contacted</span>}
        {customer.closedCount > 0 && <span className="badge badge--good">{customer.closedCount} closed</span>}
      </div>
      <div className="row">
        <button
          type="button"
          className="btn"
          aria-expanded={expanded}
          aria-controls={panelId}
          aria-label={`${expanded ? 'Hide' : 'Show'} inquiries for ${name}`}
          onClick={onToggle}
        >
          {expanded ? 'Hide' : 'Show'}
        </button>
        {newIds.length >= 2 && (
          <button
            type="button"
            className="btn"
            aria-label={`Mark all new as contacted for ${name}`}
            disabled={disabled}
            onClick={() => onMarkAllContacted(newIds)}
          >
            Mark all new as contacted
          </button>
        )}
      </div>
      {expanded && (
        <ul id={panelId} className="stack" aria-label={`Inquiries for ${name}`}>
          {customer.inquiries.map((inquiry) => (
            <InquiryRow key={inquiry.id} inquiry={inquiry} disabled={disabled} onChangeStatus={onChangeStatus} />
          ))}
        </ul>
      )}
    </li>
  )
}
