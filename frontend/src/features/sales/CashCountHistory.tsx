import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useId, useState } from 'react'
import { salesApi } from './api'
import { differenceLabel } from './cashCount'
import { CashCountResult } from './CashCountResult'
import type { CashCount } from './types'
import { DatePicker } from '@/shared/components/DatePicker'
import { FilterBar } from '@/shared/components/FilterBar'
import { Pagination } from '@/shared/components/Pagination'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatExpiryDate, formatMoney, todayInManila } from '@/shared/lib/format'
import { sortParams, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

/** The keys are the names the API sorts by. */
type SortKey = 'date' | 'expected' | 'counted' | 'difference' | 'countedBy'

const columns: SortColumn<SortKey>[] = [
  { key: 'date', label: 'Date' },
  { key: 'expected', label: 'Expected', className: 'num' },
  { key: 'counted', label: 'Counted', className: 'num' },
  { key: 'difference', label: 'Difference' },
  { key: 'countedBy', label: 'Counted by' },
]
const newestFirst: Sort<SortKey> = { by: 'date', dir: 'desc' }

/** One day: a row, and under it the full count once opened. */
function CountRow({ count }: { count: CashCount }) {
  const [open, setOpen] = useState(false)
  const panelId = useId()
  const day = formatExpiryDate(count.date)

  return (
    <tbody role="rowgroup">
      <tr role="row">
        <th role="rowheader" scope="row">{day}</th>
        <td role="cell" data-label="Expected" className="num">{formatMoney(count.expected)}</td>
        <td role="cell" data-label="Counted" className="num">{formatMoney(count.counted)}</td>
        <td role="cell" data-label="Difference">
          {differenceLabel(count.difference)} {count.salesChanged && <span className="badge">Sales changed</span>}
        </td>
        <td role="cell" data-label="Counted by">{count.countedBy}</td>
        <td role="cell">
          <button
            type="button"
            className="btn"
            aria-expanded={open}
            aria-controls={open ? panelId : undefined}
            aria-label={`Details for ${day}`}
            onClick={() => setOpen((previous) => !previous)}
          >
            {open ? 'Hide' : 'Details'}
          </button>
        </td>
      </tr>
      {open && (
        <tr role="row" id={panelId}>
          <td role="cell" colSpan={columns.length + 1}>
            <CashCountResult count={count} />
          </td>
        </tr>
      )}
    </tbody>
  )
}

/** The counts of earlier days. The server gives them only with the Sales permission. */
export function CashCountHistory() {
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(1)
  const [sort, setSort] = useState(newestFirst)
  const changeSort = (next: Sort<SortKey>) => {
    setSort(next)
    setPage(1)
  }

  const params = { from, to, page, ...sortParams(sort, newestFirst) }
  const list = useQuery({
    queryKey: ['admin', 'sales', 'cash-count', 'list', params],
    queryFn: () => salesApi.cashCounts(params),
    placeholderData: keepPreviousData,
  })
  const data = list.data
  const today = todayInManila()

  const dateFilter = (id: string, label: string, value: string, onChange: (day: string) => void, min?: string, max?: string) => (
    <div className={`field filters__date${label === 'To' ? ' filters__date--end' : ''}`}>
      <label id={`${id}-label`} htmlFor={id}>
        {label}
      </label>
      <div className="filters__date-control">
        <DatePicker
          id={id}
          labelId={`${id}-label`}
          value={value}
          min={min}
          max={max}
          today={today}
          onChange={(day) => {
            onChange(day)
            setPage(1)
          }}
        />
        {value && (
          <button
            type="button"
            className="btn filters__clear"
            aria-label={`Clear ${label}`}
            title="Clear"
            onClick={() => {
              onChange('')
              setPage(1)
            }}
          >
            ✕
          </button>
        )}
      </div>
    </div>
  )

  const reveal = useReveal(list.isPending)

  return (
    <section className="stack" aria-labelledby="earlier-counts">
      <h2 id="earlier-counts">Earlier counts</h2>
      <FilterBar label="Filter earlier counts">
        {dateFilter('counts-from', 'From', from, setFrom, undefined, to || today)}
        {dateFilter('counts-to', 'To', to, setTo, from || undefined, today)}
        <SortSelect id="counts-sort" columns={columns} sort={sort} onSort={changeSort} phoneOnly />
      </FilterBar>

      {list.isPending && <Loading label="Loading…" shape="table" />}
      {list.isError && (
        <div role="alert" className="alert alert--error row row--between">
          <span>Could not load the earlier counts.</span>
          <button type="button" className="btn" onClick={() => void list.refetch()}>
            Retry
          </button>
        </div>
      )}
      {data && data.items.length === 0 && <p>No counts found.</p>}
      {data && data.items.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          {/* The roles restate the table semantics, which the phone's card layout would otherwise drop. */}
          <table className="report-table" role="table" aria-label="Earlier counts">
            <thead role="rowgroup">
              <tr role="row">
                {columns.map((column) => (
                  <SortableHeader key={column.key} column={column} sort={sort} onSort={changeSort} />
                ))}
                <th role="columnheader" scope="col"><span className="sr-only">Show details</span></th>
              </tr>
            </thead>
            {data.items.map((count) => (
              <CountRow key={count.date} count={count} />
            ))}
          </table>
          <Pagination page={page} pageSize={data.pageSize} total={data.total} onChange={setPage} />
        </div>
      )}
    </section>
  )
}
