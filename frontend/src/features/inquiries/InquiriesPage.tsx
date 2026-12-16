import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { adminInquiriesApi } from './api'
import { CustomerCard } from './CustomerCard'
import { InquiryRow } from './InquiryRow'
import type { InquiryStatus } from './types'
import { ApiError } from '@/shared/api/client'
import { Pagination } from '@/shared/components/Pagination'

const SEARCH_DEBOUNCE_MS = 300

const filters: { label: string; value: InquiryStatus | '' }[] = [
  { label: 'All', value: '' },
  { label: 'New', value: 'New' },
  { label: 'Contacted', value: 'Contacted' },
  { label: 'Closed', value: 'Closed' },
]

export function InquiriesPage() {
  const queryClient = useQueryClient()
  // The dashboard card links here with ?followUp=due. It only sets the starting state; nothing is written back to the URL.
  const [searchParams] = useSearchParams()
  const [dueOnly, setDueOnly] = useState(() => searchParams.get('followUp') === 'due')
  const [status, setStatus] = useState<InquiryStatus | ''>(() => (searchParams.get('followUp') === 'due' ? '' : 'New'))
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [grouped, setGrouped] = useState(true)
  const [page, setPage] = useState(1)
  // Explicit user choice per customer key; absent = default (open only when the customer shows a single inquiry).
  const [expansion, setExpansion] = useState<Record<string, boolean>>({})

  useEffect(() => {
    const trimmed = searchInput.trim()
    if (trimmed === search) return
    const timer = setTimeout(() => {
      setSearch(trimmed)
      setPage(1)
    }, SEARCH_DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [searchInput, search])

  const params = {
    status: status || undefined,
    followUp: dueOnly ? ('due' as const) : undefined,
    search: search || undefined,
    page,
  }

  // Under ['admin', ...] so every refresh after a follow-up, status or sale change updates the number too.
  const dueCount = useQuery({ queryKey: ['admin', 'inquiries', 'follow-up-count'], queryFn: adminInquiriesApi.followUpCount })
  const dueLabel = dueCount.data ? `Follow-up due (${dueCount.data.due})` : 'Follow-up due'

  const customers = useQuery({
    queryKey: ['admin', 'inquiries', 'customers', status, dueOnly, search, grouped, page],
    queryFn: () => adminInquiriesApi.customers(params),
    placeholderData: keepPreviousData,
    enabled: grouped,
  })
  const flat = useQuery({
    queryKey: ['admin', 'inquiries', 'flat', status, dueOnly, search, grouped, page],
    queryFn: () => adminInquiriesApi.inquiries(params),
    placeholderData: keepPreviousData,
    enabled: !grouped,
  })
  const current = grouped ? customers : flat
  const data = current.data

  // After a failure the list may be stale (for example a row that was sold elsewhere), so refresh it either way.
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['admin'] })
  const update = useMutation({
    mutationFn: ({ id, to }: { id: string; to: InquiryStatus }) => adminInquiriesApi.updateInquiryStatus(id, to),
    onSuccess: refresh,
    onError: refresh,
  })
  const bulk = useMutation({
    mutationFn: (ids: string[]) => adminInquiriesApi.updateInquiriesStatus(ids, 'Contacted'),
    onSuccess: refresh,
    onError: refresh,
  })
  const busy = update.isPending || bulk.isPending
  const failure = update.isError ? update.error : bulk.isError ? bulk.error : null
  // A conflict carries the server's own sentence (for example "Void the sale before reopening this inquiry.").
  const failureMessage =
    failure instanceof ApiError && failure.status === 409 ? failure.message : 'Could not update the inquiry. Please try again.'
  const changeStatus = (id: string, to: InquiryStatus) => update.mutate({ id, to })

  return (
    <div className="stack">
      <h1>Inquiries</h1>

      <div className="chips" role="group" aria-label="Filter by status">
        {filters.map((filter) => (
          <button
            key={filter.label}
            type="button"
            className="chip"
            aria-pressed={!dueOnly && status === filter.value}
            onClick={() => {
              setStatus(filter.value)
              setDueOnly(false)
              setPage(1)
            }}
          >
            {filter.label}
          </button>
        ))}
        <button
          type="button"
          className="chip"
          aria-pressed={dueOnly}
          onClick={() => {
            setStatus('')
            setDueOnly(true)
            setPage(1)
          }}
        >
          {dueLabel}
        </button>
      </div>

      <div className="inquiries-toolbar">
        <input
          type="search"
          aria-label="Search inquiries"
          placeholder="Search name, phone or email"
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
        />
        <label className="inquiries-toolbar__toggle">
          <input
            type="checkbox"
            checked={grouped}
            onChange={(event) => {
              setGrouped(event.target.checked)
              setPage(1)
            }}
          />
          Group by customer
        </label>
      </div>

      {(update.isError || bulk.isError) && (
        <div role="alert" className="alert alert--error">
          {failureMessage}
        </div>
      )}
      {current.isPending && <p role="status">Loading inquiries…</p>}
      {current.isError && (
        <div role="alert" className="alert alert--error">
          Could not load inquiries. Please try again.
        </div>
      )}
      {data && data.items.length === 0 && <p>No inquiries in this view.</p>}
      {data && data.items.length > 0 && (
        <>
          {grouped && customers.data && (
            <ul className="stack" aria-label="Customers">
              {customers.data.items.map((customer) => {
                const defaultExpanded = customer.inquiries.length === 1
                return (
                  <CustomerCard
                    key={customer.key}
                    customer={customer}
                    expanded={expansion[customer.key] ?? defaultExpanded}
                    disabled={busy}
                    onToggle={() =>
                      setExpansion((previous) => ({
                        ...previous,
                        [customer.key]: !(previous[customer.key] ?? defaultExpanded),
                      }))
                    }
                    onChangeStatus={changeStatus}
                    onMarkAllContacted={(ids) => bulk.mutate(ids)}
                  />
                )
              })}
            </ul>
          )}
          {!grouped && flat.data && (
            <ul className="stack" aria-label="Inquiries">
              {flat.data.items.map((inquiry) => (
                <InquiryRow key={inquiry.id} inquiry={inquiry} showCustomer disabled={busy} onChangeStatus={changeStatus} />
              ))}
            </ul>
          )}
          <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />
        </>
      )}
    </div>
  )
}
