import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { salesApi } from './api'
import { customerLabel, paymentLabel, paymentLabels, sourceLabels } from './labels'
import { PeriodChips } from './PeriodChips'
import type { SalesPeriod } from './types'
import { useAuth } from '@/features/auth'
import { FilterBar, SelectFilter, TextFilter } from '@/shared/components/FilterBar'
import { Pagination } from '@/shared/components/Pagination'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatDateTime, formatMoney } from '@/shared/lib/format'
import { sortParams, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { useDebouncedSearch } from '@/shared/lib/useDebouncedSearch'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

const sourceOptions = [
  { value: '', label: 'All sources' },
  ...Object.entries(sourceLabels).map(([value, label]) => ({ value, label })),
]

const discountOptions = [
  { value: '', label: 'All sales' },
  { value: 'senior', label: 'Senior citizen' },
  { value: 'pwd', label: 'PWD' },
  { value: 'any', label: 'Any discount' },
]

const paymentOptions = [
  { value: '', label: 'All payments' },
  ...Object.entries(paymentLabels).map(([value, label]) => ({ value, label })),
  { value: 'none', label: 'Not recorded' },
]

/** The keys are the names the API sorts by. */
type SortKey = 'soldAt' | 'customer' | 'source' | 'payment' | 'total' | 'soldBy'

const columns: SortColumn<SortKey>[] = [
  { key: 'soldAt', label: 'Time' },
  { key: 'customer', label: 'Customer' },
  { key: 'source', label: 'Source' },
  { key: 'payment', label: 'Paid by' },
  { key: 'total', label: 'Total', className: 'num' },
  { key: 'soldBy', label: 'Sold by' },
]
const newestFirst: Sort<SortKey> = { by: 'soldAt', dir: 'desc' }

/** Every sale, from an inquiry or not. Without the `sales` permission the server gives only today's, so there is no period to choose. */
export function SalesPage() {
  const { can } = useAuth()
  const everyDay = can('sales')
  const [period, setPeriod] = useState<SalesPeriod>('today')
  const [source, setSource] = useState('')
  const [discount, setDiscount] = useState('')
  const [payment, setPayment] = useState('')
  const [page, setPage] = useState(1)
  const [sort, setSort] = useState(newestFirst)
  const { input, setInput, term } = useDebouncedSearch(() => setPage(1))
  const changeSort = (next: Sort<SortKey>) => {
    setSort(next)
    setPage(1)
  }

  const params = { period: everyDay ? period : undefined, source, discount, payment, search: term, page, ...sortParams(sort, newestFirst) }
  const sales = useQuery({
    queryKey: ['admin', 'sales', 'list', params],
    queryFn: () => salesApi.list(params),
    placeholderData: keepPreviousData,
  })

  const reveal = useReveal(sales.isPending)

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Sales</h1>
        <Link to="/admin/sales/new" className="btn btn-primary">
          New sale
        </Link>
      </div>
      {!everyDay && <p className="muted">Showing today's sales.</p>}

      <FilterBar label="Filter sales">
        {everyDay && (
          <PeriodChips
            label="Period"
            value={period}
            onChange={(next) => {
              setPeriod(next)
              setPage(1)
            }}
          />
        )}
        <TextFilter id="sales-search" label="Search customer" value={input} onChange={setInput} />
        <SelectFilter
          id="sales-source"
          label="Source"
          value={source}
          onChange={(next) => {
            setSource(next)
            setPage(1)
          }}
          options={sourceOptions}
        />
        <SelectFilter
          id="sales-discount"
          label="Discount"
          value={discount}
          onChange={(next) => {
            setDiscount(next)
            setPage(1)
          }}
          options={discountOptions}
        />
        <SelectFilter
          id="sales-payment"
          label="Paid by"
          value={payment}
          onChange={(next) => {
            setPayment(next)
            setPage(1)
          }}
          options={paymentOptions}
        />
        <SortSelect id="sales-sort" columns={columns} sort={sort} onSort={changeSort} phoneOnly />
      </FilterBar>

      {sales.isPending && <Loading label="Loading sales…" shape="table" />}
      {sales.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the sales. Please try again.
        </div>
      )}
      {sales.data && sales.data.items.length === 0 && <p>No sales found.</p>}
      {sales.data && sales.data.items.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          {/* The roles restate the table semantics, which the phone's card layout would otherwise drop. */}
          <table className="report-table" role="table" aria-label="Sales">
            <thead role="rowgroup">
              <tr role="row">
                {columns.map((column) => (
                  <SortableHeader key={column.key} column={column} sort={sort} onSort={changeSort} />
                ))}
              </tr>
            </thead>
            <tbody role="rowgroup">
              {sales.data.items.map((sale) => (
                <tr key={sale.id} role="row">
                  <th role="rowheader" scope="row">
                    <Link to={`/admin/sales/${sale.id}`} className="tap-link">
                      {formatDateTime(sale.soldAt)}
                    </Link>
                  </th>
                  <td role="cell" data-label="Customer" className="sale-customer">
                    {customerLabel(sale.customerName)}{' '}
                    {sale.status === 'Voided' && <span className="badge badge--bad">Voided</span>}{' '}
                    {sale.discountType && <span className="badge">{sale.discountType === 'Pwd' ? 'PWD' : 'Senior'}</span>}
                  </td>
                  <td role="cell" data-label="Source">{sourceLabels[sale.source]}</td>
                  <td role="cell" data-label="Paid by">{paymentLabel(sale.paymentMethod)}</td>
                  <td role="cell" data-label="Total" className="num">{formatMoney(sale.total)}</td>
                  <td role="cell" data-label="Sold by">{sale.soldBy}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <Pagination page={page} pageSize={sales.data.pageSize} total={sales.data.total} onChange={setPage} />
        </div>
      )}
    </div>
  )
}
