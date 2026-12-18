import { useRef, useState } from 'react'
import { ContactLinks } from './contacts'
import { FollowUpControl } from './FollowUpControl'
import { InquiryNotes } from './InquiryNotes'
import type { Inquiry, InquiryStatus } from './types'
import { MarkSoldModal, SaleDetails } from '@/features/sales'
import { formatDateTime } from '@/shared/lib/format'

const actions: Record<InquiryStatus, { label: string; to: InquiryStatus }[]> = {
  New: [
    { label: 'Mark contacted', to: 'Contacted' },
    { label: 'Close', to: 'Closed' },
  ],
  Contacted: [
    { label: 'Close', to: 'Closed' },
    { label: 'Reopen', to: 'New' },
  ],
  Closed: [{ label: 'Reopen', to: 'New' }],
}

const badgeClass: Record<InquiryStatus, string> = {
  New: 'badge badge--rx',
  Contacted: 'badge',
  Closed: 'badge badge--good',
}

interface Props {
  inquiry: Inquiry
  /** Flat view: there is no customer header, so the row shows the name and contact links itself. */
  showCustomer?: boolean
  disabled: boolean
  onChangeStatus: (id: string, to: InquiryStatus) => void
}

/** Compact inquiry row shared by the grouped and the flat view. */
export function InquiryRow({ inquiry, showCustomer = false, disabled, onChangeStatus }: Props) {
  const [markSoldOpen, setMarkSoldOpen] = useState(false)
  const markSoldButton = useRef<HTMLButtonElement>(null)
  const sale = inquiry.sale
  return (
    <li className="inquiry-row">
      {showCustomer && <strong>{inquiry.customerName}</strong>}
      {showCustomer && <ContactLinks phones={[inquiry.phone]} emails={inquiry.email ? [inquiry.email] : []} />}
      <div className="row">
        <span className="muted">{formatDateTime(inquiry.createdAt)}</span>
        <span className={badgeClass[inquiry.status]}>{inquiry.status}</span>
        {sale && <span className="badge badge--good">Sold</span>}
      </div>
      <ul className="inquiry-row__items" aria-label={`Items for ${inquiry.customerName}`}>
        {inquiry.items.map((line) => (
          <li key={line.productId} className="row">
            <span>
              {line.quantity} × {line.productName}
            </span>
            {line.isPrescriptionOnly && <span className="badge badge--rx">Rx</span>}
          </li>
        ))}
      </ul>
      {inquiry.message && <p className="muted inquiry-row__message">{inquiry.message}</p>}
      {/* Follow-up and notes live together in one box so they read as "keep track of this lead", apart from the status buttons below. */}
      <div className="inquiry-row__track">
        <FollowUpControl inquiry={inquiry} />
        <InquiryNotes inquiry={inquiry} />
      </div>
      {sale ? (
        <>
          <SaleDetails sale={sale} />
          {/* A sold inquiry is always Closed; if the list says otherwise, offer Close so the row can never stay stuck open. */}
          {inquiry.status !== 'Closed' && (
            <div className="row inquiry-row__actions">
              <button
                type="button"
                className="btn"
                aria-label={`Close for ${inquiry.customerName}`}
                disabled={disabled}
                onClick={() => onChangeStatus(inquiry.id, 'Closed')}
              >
                Close
              </button>
            </div>
          )}
        </>
      ) : (
        <div className="row inquiry-row__actions">
          {actions[inquiry.status].map((action) => (
            <button
              key={action.label}
              type="button"
              className="btn"
              aria-label={`${action.label} for ${inquiry.customerName}`}
              disabled={disabled}
              onClick={() => onChangeStatus(inquiry.id, action.to)}
            >
              {action.label}
            </button>
          ))}
          <button
            ref={markSoldButton}
            type="button"
            className="btn"
            aria-label={`Mark as sold for ${inquiry.customerName}`}
            disabled={disabled}
            onClick={() => setMarkSoldOpen(true)}
          >
            Mark as sold
          </button>
        </div>
      )}
      {markSoldOpen && (
        <MarkSoldModal
          inquiryId={inquiry.id}
          customerName={inquiry.customerName}
          onClose={() => setMarkSoldOpen(false)}
          returnFocusTo={markSoldButton}
        />
      )}
    </li>
  )
}
