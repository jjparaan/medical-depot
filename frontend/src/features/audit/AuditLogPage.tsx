import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { adminAuditApi } from './api'
import { AuditEntryRow } from './AuditEntryRow'
import { AuditFilters, type AuditFilterValues } from './AuditFilters'
import { Pagination } from '@/shared/components/Pagination'

const SEARCH_DEBOUNCE_MS = 300

/** The Audit log: a read-only, filterable, paged list of who did what and when, newest first. */
export function AuditLogPage() {
  const [filters, setFilters] = useState<AuditFilterValues>({ from: '', to: '', role: '', actorId: '', area: '' })
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)

  // Same debounce as the inquiries search: the term is sent once typing pauses, and a new term starts at page 1.
  useEffect(() => {
    const trimmed = searchInput.trim()
    if (trimmed === search) return
    const timer = setTimeout(() => {
      setSearch(trimmed)
      setPage(1)
    }, SEARCH_DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [searchInput, search])

  const options = useQuery({ queryKey: ['admin', 'audit', 'filters'], queryFn: adminAuditApi.filters })

  const params = {
    from: filters.from || undefined,
    to: filters.to || undefined,
    role: filters.role || undefined,
    actorId: filters.actorId || undefined,
    area: filters.area || undefined,
    search: search || undefined,
    page,
  }
  const list = useQuery({
    queryKey: ['admin', 'audit', 'list', params],
    queryFn: () => adminAuditApi.list(params),
    placeholderData: keepPreviousData,
  })
  const data = list.data

  return (
    <div className="stack">
      <h1>Audit log</h1>

      <AuditFilters
        values={filters}
        search={searchInput}
        options={options.data}
        onChange={(patch) => {
          setFilters((previous) => ({ ...previous, ...patch }))
          setPage(1)
        }}
        onSearch={setSearchInput}
      />

      {list.isPending && <p role="status">Loading the audit log…</p>}
      {list.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the audit log. Please try again.
        </div>
      )}
      {data && data.items.length === 0 && <p>No entries match.</p>}
      {data && data.items.length > 0 && (
        <>
          <table className="audit-grid" role="table" aria-label="Audit entries">
            <thead role="rowgroup">
              <tr role="row">
                <th role="columnheader" scope="col">Audited On</th>
                <th role="columnheader" scope="col">Area</th>
                <th role="columnheader" scope="col">Details</th>
                <th role="columnheader" scope="col">By</th>
                <th role="columnheader" scope="col"><span className="sr-only">Show details</span></th>
              </tr>
            </thead>
            {data.items.map((entry) => (
              <AuditEntryRow key={entry.id} entry={entry} />
            ))}
          </table>
          <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />
        </>
      )}
    </div>
  )
}
