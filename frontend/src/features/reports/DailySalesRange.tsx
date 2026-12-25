import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { isDay } from './format'
import { PaymentsTable } from './PaymentsTable'
import { PrintButton, PrintHeader } from './PrintParts'
import { ReportSection } from './ReportSection'
import { dailyRows } from './salesCsv'
import type { DailySales, DailySalesRow, DayCash, SalesTotals } from './types'
import { differenceLabel } from '@/features/sales'
import { DatePicker } from '@/shared/components/DatePicker'
import { FilterBar } from '@/shared/components/FilterBar'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { daysFromTodayInManila, formatExpiryDate, formatMoney, todayInManila } from '@/shared/lib/format'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'

/** The most days one range may cover, both ends included (the server enforces the same). */
const MAX_DAYS = 92

type SortKey = 'date' | 'sales' | 'revenue' | 'vatRemoved' | 'discount' | 'cost' | 'profit' | 'cash'

const columns: SortColumn<SortKey>[] = [
  { key: 'date', label: 'Date' },
  { key: 'sales', label: 'Sales', className: 'num' },
  { key: 'revenue', label: 'Revenue', className: 'num' },
  { key: 'vatRemoved', label: 'VAT removed', className: 'num' },
  { key: 'discount', label: 'Discount', className: 'num' },
  { key: 'cost', label: 'Cost', className: 'num' },
  { key: 'profit', label: 'Profit', className: 'num' },
  { key: 'cash', label: 'Cash count', className: 'num' },
]
const sortValues: Record<SortKey, (row: DailySalesRow) => string | number | null> = {
  date: (row) => row.date,
  sales: (row) => row.salesCount,
  revenue: (row) => row.revenue,
  vatRemoved: (row) => row.vatRemoved,
  discount: (row) => row.discount,
  cost: (row) => row.cost,
  profit: (row) => row.profit,
  // Uncounted days have no difference, so they come last either way.
  cash: (row) => row.cash?.differenceNow ?? null,
}

function Figures({ totals }: { totals: SalesTotals }) {
  return (
    <>
      <td role="cell" data-label="Sales" className="num">{totals.salesCount}</td>
      <td role="cell" data-label="Revenue" className="num">{formatMoney(totals.revenue)}</td>
      <td role="cell" data-label="VAT removed" className="num">{formatMoney(totals.vatRemoved)}</td>
      <td role="cell" data-label="Discount" className="num">{formatMoney(totals.discount)}</td>
      <td role="cell" data-label="Cost" className="num">{formatMoney(totals.cost)}</td>
      <td role="cell" data-label="Profit" className="num">{formatMoney(totals.profit)}</td>
    </>
  )
}

/** A day's difference against the sales on record now. */
function CashCell({ cash }: { cash: DayCash | null }) {
  return (
    <td role="cell" data-label="Cash count" className="num">
      {cash ? differenceLabel(cash.differenceNow) : <span className="muted">Not counted</span>}
      {cash?.salesChanged && <span className="report-table__note muted">Sales changed after this count</span>}
    </td>
  )
}

/** What is wrong with the range, or null when it can be asked for. */
function rangeError(from: string, to: string, today: string): string | null {
  if (!isDay(from) || !isDay(to)) return 'Enter a date as yyyy-MM-dd.'
  if (from > to) return 'From cannot be after To.'
  if ((Date.parse(to) - Date.parse(from)) / 86_400_000 >= MAX_DAYS) return `Choose ${MAX_DAYS} days or fewer.`
  return to > today ? 'To cannot be after today.' : null
}

/** A row per day between two dates (the last 7 days unless the address says otherwise). */
export function DailySalesRange() {
  const [params, setParams] = useSearchParams()
  const [sort, setSort] = useState<Sort<SortKey>>({ by: 'date', dir: 'desc' })
  const today = todayInManila()
  const from = params.get('from') || daysFromTodayInManila(-6)
  const to = params.get('to') || today
  const error = rangeError(from, to, today)
  const query = useQuery({
    queryKey: ['admin', 'reports', 'sales', from, to],
    queryFn: () => reportsApi.dailySales(from, to),
    enabled: error === null,
  })

  const change = (key: 'from' | 'to', value: string) => {
    const next = new URLSearchParams(params)
    next.set(key, value)
    setParams(next, { replace: true })
  }
  const toDay = (day: string) => {
    const next = new URLSearchParams(params)
    next.set('day', day)
    return { search: `?${next}` }
  }

  const dateField = (key: 'from' | 'to', label: string, value: string) => (
    <div className={`field filters__date${key === 'to' ? ' filters__date--end' : ''}`}>
      <label id={`sales-${key}-label`} htmlFor={`sales-${key}`}>
        {label}
      </label>
      <div className="filters__date-control">
        <DatePicker
          id={`sales-${key}`}
          labelId={`sales-${key}-label`}
          // The picker cannot show text that is not a date.
          value={isDay(value) ? value : ''}
          max={today}
          today={today}
          onChange={(day) => change(key, day)}
        />
      </div>
    </div>
  )

  return (
    <div className="daily-report stack">
      {!error && <PrintHeader dates={`${formatExpiryDate(from)} to ${formatExpiryDate(to)}`} />}
      <FilterBar label="Choose the dates">
        {dateField('from', 'From', from)}
        {dateField('to', 'To', to)}
      </FilterBar>
      {!error && query.data && <PrintButton />}
      {error ? (
        <p role="alert" className="field-error">{error}</p>
      ) : (
        <ReportSection
          id="daily-sales"
          title="Daily sales"
          query={query}
          // A day with no sales is listed with zeros, so a range is never empty.
          isEmpty={() => false}
          emptyText=""
          onExport={(report: DailySales) => downloadCsv(`daily-sales-${report.from}-to-${report.to}.csv`, dailyRows(report))}
        >
          {(report) => (
            <>
              <SortSelect id="daily-sales-sort" columns={columns} sort={sort} onSort={setSort} phoneOnly />
              {/* The roles restate the table semantics, which the phone's card layout would otherwise drop. */}
              <table className="report-table" role="table" aria-label="Daily sales">
                <thead role="rowgroup">
                  <tr role="row">
                    {columns.map((column) => (
                      <SortableHeader key={column.key} column={column} sort={sort} onSort={setSort} />
                    ))}
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {sortRows(report.days, sort, sortValues).map((row) => (
                    <tr key={row.date} role="row">
                      <th role="rowheader" scope="row">
                        <Link to={toDay(row.date)} className="tap-link">{formatExpiryDate(row.date)}</Link>
                      </th>
                      <Figures totals={row} />
                      <CashCell cash={row.cash} />
                    </tr>
                  ))}
                </tbody>
                <tfoot role="rowgroup">
                  <tr role="row">
                    <th role="rowheader" scope="row">Total</th>
                    <Figures totals={report.total} />
                    {/* Counts are not added up; the cell keeps the columns in line. */}
                    <td role="cell" />
                  </tr>
                </tfoot>
              </table>
            </>
          )}
        </ReportSection>
      )}
      {/* The section above says when the report is loading or could not be read, also when older figures are still held. */}
      {!error && query.isSuccess && (
        <ReportSection
          id="range-payments"
          title="Payments"
          query={query}
          isEmpty={(report) => report.payments.length === 0}
          emptyText="No sales in these dates."
        >
          {(report) => <PaymentsTable rows={report.payments} />}
        </ReportSection>
      )}
    </div>
  )
}
