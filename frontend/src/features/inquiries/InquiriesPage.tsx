import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { adminInquiriesApi } from './api'
import type { InquiryStatus } from './types'
import { Pagination } from '@/shared/components/Pagination'
import { formatDateTime } from '@/shared/lib/format'

const filters: { label: string; value: InquiryStatus | '' }[] = [
  { label: 'All', value: '' },
  { label: 'New', value: 'New' },
  { label: 'Contacted', value: 'Contacted' },
  { label: 'Closed', value: 'Closed' },
]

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

// Customer-supplied values are untrusted: never let them add URI parameters (mailto: ?bcc=, tel: ;ext= ...).
const mailtoHref = (email: string) => `mailto:${encodeURIComponent(email).replace(/%40/g, '@')}`

function PhoneContact({ phone }: { phone: string }) {
  const dialable = phone.replace(/[^\d+]/g, '')
  return dialable ? <a href={`tel:${dialable}`} className="tap-link">{phone}</a> : <span>{phone}</span>
}

export function InquiriesPage() {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<InquiryStatus | ''>('New')
  const [page, setPage] = useState(1)

  const inquiries = useQuery({
    queryKey: ['admin', 'inquiries', status, page],
    queryFn: () => adminInquiriesApi.inquiries({ status: status || undefined, page }),
    placeholderData: keepPreviousData,
  })

  const update = useMutation({
    mutationFn: ({ id, to }: { id: string; to: InquiryStatus }) => adminInquiriesApi.updateInquiryStatus(id, to),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['admin'] }),
  })

  return (
    <div className="stack">
      <h1>Inquiries</h1>

      <div className="chips" role="group" aria-label="Filter by status">
        {filters.map((filter) => (
          <button
            key={filter.label}
            type="button"
            className="chip"
            aria-pressed={status === filter.value}
            onClick={() => {
              setStatus(filter.value)
              setPage(1)
            }}
          >
            {filter.label}
          </button>
        ))}
      </div>

      {update.isError && (
        <div role="alert" className="alert alert--error">
          Could not update the inquiry. Please try again.
        </div>
      )}
      {inquiries.isPending && <p role="status">Loading inquiries…</p>}
      {inquiries.isError && (
        <div role="alert" className="alert alert--error">
          Could not load inquiries. Please try again.
        </div>
      )}
      {inquiries.data && inquiries.data.items.length === 0 && <p>No inquiries in this view.</p>}
      {inquiries.data && inquiries.data.items.length > 0 && (
        <>
          <ul className="stack" aria-label="Inquiries">
            {inquiries.data.items.map((inquiry) => (
              <li key={inquiry.id} className="card stack">
                <div className="row row--between">
                  <strong>{inquiry.customerName}</strong>
                  <span className={badgeClass[inquiry.status]}>{inquiry.status}</span>
                </div>
                <span className="muted">{formatDateTime(inquiry.createdAt)}</span>
                <span className="row">
                  <PhoneContact phone={inquiry.phone} />
                  {inquiry.email && <a href={mailtoHref(inquiry.email)} className="tap-link">{inquiry.email}</a>}
                </span>
                {inquiry.message && <p>{inquiry.message}</p>}
                <ul aria-label={`Items for ${inquiry.customerName}`}>
                  {inquiry.items.map((line) => (
                    <li key={line.productId} className="row">
                      <span>
                        {line.quantity} × {line.productName}
                      </span>
                      {line.isPrescriptionOnly && <span className="badge badge--rx">Rx</span>}
                    </li>
                  ))}
                </ul>
                <div className="row">
                  {actions[inquiry.status].map((action) => (
                    <button
                      key={action.label}
                      type="button"
                      className="btn"
                      aria-label={`${action.label} for ${inquiry.customerName}`}
                      disabled={update.isPending}
                      onClick={() => update.mutate({ id: inquiry.id, to: action.to })}
                    >
                      {action.label}
                    </button>
                  ))}
                </div>
              </li>
            ))}
          </ul>
          <Pagination
            page={page}
            pageSize={inquiries.data.pageSize}
            total={inquiries.data.total}
            onChange={setPage}
          />
        </>
      )}
    </div>
  )
}
