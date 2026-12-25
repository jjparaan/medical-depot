import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useLocation, useSearchParams } from 'react-router-dom'
import { adminInquiriesApi } from './api'
import { CustomerCard } from './CustomerCard'
import { InquiryRow } from './InquiryRow'
import type { InquiryStatus } from './types'
import { ApiError } from '@/shared/api/client'
import { ToggleField } from '@/shared/components/Field'
import { FilterBar, TextFilter } from '@/shared/components/FilterBar'
import { Pagination } from '@/shared/components/Pagination'
import { notify } from '@/shared/lib/notify'
import { useDebouncedSearch } from '@/shared/lib/useDebouncedSearch'
import { useGlide } from '@/shared/lib/useGlide'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

const filters: { label: string; value: InquiryStatus | '' }[] = [
  { label: 'All', value: '' },
  { label: 'New', value: 'New' },
  { label: 'Contacted', value: 'Contacted' },
  { label: 'Closed', value: 'Closed' },
]

export function InquiriesPage() {
  const queryClient = useQueryClient()
  // The follow-up chip follows the URL, so a link to ?followUp=due (the dashboard card, the bell) works while the page is open.
  const [searchParams, setSearchParams] = useSearchParams()
  const dueOnly = searchParams.get('followUp') === 'due'
  // A sale links here with its customer's name in the history state: that customer's inquiries, whatever their status.
  const [linkedCustomer] = useState((useLocation().state as { customer?: string } | null)?.customer)
  const [status, setStatus] = useState<InquiryStatus | ''>(linkedCustomer ? '' : 'New')
  function setDueOnly(due: boolean) {
    const next = new URLSearchParams(searchParams)
    next.delete('status') // a chosen chip ends the link's choice, so following the link again is a change again
    if (due) next.set('followUp', 'due')
    else next.delete('followUp')
    setSearchParams(next, { replace: true })
  }
  const chips = useGlide<HTMLDivElement>(dueOnly ? 'due' : status)
  const [grouped, setGrouped] = useState(true)
  const [page, setPage] = useState(1)
  const { input: searchInput, setInput: setSearchInput, term: search, clear: clearSearch } = useDebouncedSearch(() => setPage(1), linkedCustomer)
  // The bell links to ?status=New. Arriving there shows the New chip with no search, so the announced inquiry is in view.
  const linkedNew = searchParams.get('status') === 'New'
  const [seenLinkedNew, setSeenLinkedNew] = useState(linkedNew)
  if (seenLinkedNew !== linkedNew) {
    setSeenLinkedNew(linkedNew)
    if (linkedNew) {
      setStatus('New')
      clearSearch()
      setPage(1)
    }
  }
  // A link can switch the chip while the page is open on a later page; start the new view from page 1.
  const [seenDueOnly, setSeenDueOnly] = useState(dueOnly)
  if (seenDueOnly !== dueOnly) {
    setSeenDueOnly(dueOnly)
    setPage(1)
  }
  // Explicit user choice per customer key; absent = default (open only when the customer shows a single inquiry).
  const [expansion, setExpansion] = useState<Record<string, boolean>>({})

  const params = {
    status: dueOnly ? undefined : status || undefined,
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
  // A toast, not a banner: the button clicked can be far down the list. A conflict carries the server's own sentence
  // (for example "Void the sale before reopening this inquiry.").
  const failed = (failure: unknown) => {
    notify.error(failure instanceof ApiError && failure.status === 409 ? failure.message : 'Could not update the inquiry. Please try again.')
    void refresh()
  }
  const update = useMutation({
    mutationFn: ({ id, to }: { id: string; to: InquiryStatus }) => adminInquiriesApi.updateInquiryStatus(id, to),
    onSuccess: (_saved, { to }) => {
      notify.success(`Inquiry marked ${to}.`)
      return refresh()
    },
    onError: failed,
  })
  const bulk = useMutation({
    mutationFn: (ids: string[]) => adminInquiriesApi.updateInquiriesStatus(ids, 'Contacted'),
    onSuccess: ({ updated }) => {
      notify.success(`${updated} ${updated === 1 ? 'inquiry' : 'inquiries'} marked Contacted.`)
      return refresh()
    },
    onError: failed,
  })
  const busy = update.isPending || bulk.isPending
  const changeStatus = (id: string, to: InquiryStatus) => update.mutate({ id, to })

  const reveal = useReveal(current.isPending)

  return (
    <div className="stack">
      <h1>Inquiries</h1>

      <FilterBar label="Filter inquiries">
        <div ref={chips} className="chips glide" role="group" aria-label="Filter by status">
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
              setDueOnly(true)
              setPage(1)
            }}
          >
            {dueLabel}
          </button>
        </div>
        <TextFilter
          id="inquiry-search"
          label="Search inquiries"
          placeholder="Name, phone or email"
          value={searchInput}
          onChange={setSearchInput}
        />
        <ToggleField
          id="inquiries-grouped"
          label="Group by customer"
          checked={grouped}
          onChange={(checked) => {
            setGrouped(checked)
            setPage(1)
          }}
        />
      </FilterBar>

      {current.isPending && <Loading label="Loading inquiries…" shape="list" />}
      {current.isError && (
        <div role="alert" className="alert alert--error">
          Could not load inquiries. Please try again.
        </div>
      )}
      {data && data.items.length === 0 && <p>No inquiries in this view.</p>}
      {data && data.items.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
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
        </div>
      )}
    </div>
  )
}
