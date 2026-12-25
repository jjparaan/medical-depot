import { useQuery, type UseQueryResult } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { reportsApi } from './api'
import { BackToDays } from './BackToDays'
import { downloadCsv } from './csv'
import { PaymentsTable } from './PaymentsTable'
import { PrintButton, PrintHeader } from './PrintParts'
import { ReportSection } from './ReportSection'
import { itemRows, paymentRows, saleRows } from './salesCsv'
import type { DayItemRow, DaySaleRow, SalesDay, SalesTotals } from './types'
import { useAuth } from '@/features/auth'
import { CashCountResult, customerLabel, discountLabels, paymentLabel, sourceLabels } from '@/features/sales'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatDateTime, formatExpiryDate, formatMoney } from '@/shared/lib/format'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { useReveal } from '@/shared/lib/useSlow'

type SaleKey = 'time' | 'customer' | 'source' | 'discount' | 'total' | 'soldBy' | 'paidBy'
type ItemKey = 'product' | 'quantity' | 'revenue' | 'cost' | 'profit'

const saleColumns: SortColumn<SaleKey>[] = [
  { key: 'time', label: 'Time' },
  { key: 'customer', label: 'Customer' },
  { key: 'source', label: 'Source' },
  { key: 'discount', label: 'Discount' },
  { key: 'total', label: 'Total', className: 'num' },
  { key: 'soldBy', label: 'Sold by' },
  { key: 'paidBy', label: 'Paid by' },
]
const saleValues: Record<SaleKey, (row: DaySaleRow) => string | number | null> = {
  time: (row) => Date.parse(row.soldAt),
  customer: (row) => customerLabel(row.customerName),
  source: (row) => sourceLabels[row.source],
  discount: (row) => (row.discountType ? discountLabels[row.discountType] : null),
  total: (row) => row.total,
  soldBy: (row) => row.soldBy,
  // Blank, not "Not recorded", so that it comes last either way.
  paidBy: (row) => (row.paymentMethod ? paymentLabel(row.paymentMethod) : null),
}

const itemColumns: SortColumn<ItemKey>[] = [
  { key: 'product', label: 'Product' },
  { key: 'quantity', label: 'Quantity', className: 'num' },
  { key: 'revenue', label: 'Revenue', className: 'num' },
  { key: 'cost', label: 'Cost', className: 'num' },
  { key: 'profit', label: 'Profit', className: 'num' },
]
const itemValues: Record<ItemKey, (row: DayItemRow) => string | number> = {
  product: (row) => row.name,
  quantity: (row) => row.quantity,
  revenue: (row) => row.revenue,
  cost: (row) => row.cost,
  profit: (row) => row.profit,
}

const stats = (t: SalesTotals): [label: string, value: string][] => [
  ['Sales', String(t.salesCount)],
  ['Revenue', formatMoney(t.revenue)],
  ['VAT removed', formatMoney(t.vatRemoved)],
  ['Discount', formatMoney(t.discount)],
  ['Cost', formatMoney(t.cost)],
  ['Profit', formatMoney(t.profit)],
]

function CashCountSection({ query }: { query: UseQueryResult<SalesDay> }) {
  return (
    <ReportSection id="day-cash" title="Cash count" query={query} isEmpty={() => false} emptyText="">
      {(data) => (data.cashCount ? <CashCountResult count={data.cashCount} /> : <p>Not counted.</p>)}
    </ReportSection>
  )
}

/** One day: its totals, every sale, what was sold, the senior/PWD discounts, the payments and the cash count. Nothing is paged. */
export function DailySalesDay({ day }: { day: string }) {
  const { can } = useAuth()
  const [saleSort, setSaleSort] = useState<Sort<SaleKey>>({ by: 'time', dir: 'asc' })
  const [itemSort, setItemSort] = useState<Sort<ItemKey>>({ by: 'revenue', dir: 'desc' })
  const query = useQuery({ queryKey: ['admin', 'reports', 'sales-day', day], queryFn: () => reportsApi.salesDay(day) })
  const reveal = useReveal(query.isPending)

  // Loading, a failure and a day without sales are one card (with the day's count under it, if it was counted); the other
  // sections only appear when there are sales to put in them.
  if (!query.data || query.data.sales.length === 0) {
    return (
      <div className="daily-report stack">
        <PrintHeader dates={formatExpiryDate(day)} />
        <BackToDays />
        {query.data && <PrintButton />}
        <ReportSection
          id="sales-day"
          title={formatExpiryDate(day)}
          query={query}
          isEmpty={(data) => data.sales.length === 0}
          emptyText="No sales on this day."
        >
          {() => null}
        </ReportSection>
        {query.data?.cashCount && <CashCountSection query={query} />}
      </div>
    )
  }

  return (
    <div className="daily-report stack">
      <PrintHeader dates={formatExpiryDate(day)} />
      <BackToDays />
      <PrintButton />
      <div className={reveal ? 'stack reveal' : 'stack'}>
        <h2 className="daily-report__day">{formatExpiryDate(day)}</h2>

        <ReportSection id="day-totals" title="Totals" query={query} isEmpty={() => false} emptyText="">
          {(data) => (
            <div className="grid grid--stats">
              {stats(data.total).map(([label, value]) => (
                <section key={label} aria-label={label} className="card">
                  <div className="muted">{label}</div>
                  <div className="stat-value">{value}</div>
                </section>
              ))}
            </div>
          )}
        </ReportSection>

        <ReportSection
          id="day-sales"
          title="Sales"
          query={query}
          isEmpty={(data) => data.sales.length === 0}
          emptyText="No sales on this day."
          exportLabel="Export sales CSV"
          onExport={(data) => downloadCsv(`sales-${day}.csv`, saleRows(data))}
        >
          {(data) => (
            <>
              <SortSelect id="day-sales-sort" columns={saleColumns} sort={saleSort} onSort={setSaleSort} phoneOnly />
              {/* The roles restate the table semantics, which the phone's card layout would otherwise drop. */}
              <table className="report-table" role="table" aria-label="Sales">
                <thead role="rowgroup">
                  <tr role="row">
                    {saleColumns.map((column) => (
                      <SortableHeader key={column.key} column={column} sort={saleSort} onSort={setSaleSort} />
                    ))}
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {sortRows(data.sales, saleSort, saleValues).map((sale) => (
                    <tr key={sale.id} role="row">
                      <th role="rowheader" scope="row">
                        {can('record_sales') ? (
                          <Link to={`/admin/sales/${sale.id}`} className="tap-link">{formatDateTime(sale.soldAt)}</Link>
                        ) : (
                          formatDateTime(sale.soldAt)
                        )}
                      </th>
                      <td role="cell" data-label="Customer">
                        {customerLabel(sale.customerName)}
                        {sale.voided && <> <span className="badge badge--bad">Voided</span></>}
                      </td>
                      <td role="cell" data-label="Source">{sourceLabels[sale.source]}</td>
                      <td role="cell" data-label="Discount">{sale.discountType ? discountLabels[sale.discountType] : '—'}</td>
                      <td role="cell" data-label="Total" className="num">{formatMoney(sale.total)}</td>
                      <td role="cell" data-label="Sold by">{sale.soldBy}</td>
                      <td role="cell" data-label="Paid by">{paymentLabel(sale.paymentMethod)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
        </ReportSection>

        <ReportSection
          id="day-items"
          title="Items sold"
          query={query}
          isEmpty={(data) => data.items.length === 0}
          emptyText="No items sold."
          exportLabel="Export items CSV"
          onExport={(data) => downloadCsv(`items-${day}.csv`, itemRows(data))}
        >
          {(data) => (
            <>
              <SortSelect id="day-items-sort" columns={itemColumns} sort={itemSort} onSort={setItemSort} phoneOnly />
              <table className="report-table" role="table" aria-label="Items sold">
                <thead role="rowgroup">
                  <tr role="row">
                    {itemColumns.map((column) => (
                      <SortableHeader key={column.key} column={column} sort={itemSort} onSort={setItemSort} />
                    ))}
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {sortRows(data.items, itemSort, itemValues).map((item) => (
                    <tr key={item.productId} role="row">
                      <th role="rowheader" scope="row">{item.name}</th>
                      <td role="cell" data-label="Quantity" className="num">{item.quantity}</td>
                      <td role="cell" data-label="Revenue" className="num">{formatMoney(item.revenue)}</td>
                      <td role="cell" data-label="Cost" className="num">{formatMoney(item.cost)}</td>
                      <td role="cell" data-label="Profit" className="num">{formatMoney(item.profit)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
        </ReportSection>

        <ReportSection id="day-discounts" title="Discounts and VAT" query={query} isEmpty={() => false} emptyText="">
          {(data) => (
            <table className="report-table" role="table" aria-label="Discounts and VAT">
              <thead role="rowgroup">
                <tr role="row">
                  <th role="columnheader" scope="col">Discount</th>
                  <th role="columnheader" scope="col" className="num">Sales</th>
                  <th role="columnheader" scope="col" className="num">VAT removed</th>
                  <th role="columnheader" scope="col" className="num">Discount given</th>
                </tr>
              </thead>
              <tbody role="rowgroup">
                {data.discounts.map((row) => (
                  <tr key={row.type} role="row">
                    <th role="rowheader" scope="row">{discountLabels[row.type]}</th>
                    <td role="cell" data-label="Sales" className="num">{row.salesCount}</td>
                    <td role="cell" data-label="VAT removed" className="num">{formatMoney(row.vatRemoved)}</td>
                    <td role="cell" data-label="Discount given" className="num">{formatMoney(row.discount)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </ReportSection>

        <ReportSection
          id="day-payments"
          title="Payments"
          query={query}
          // Voided sales are left out, so a day of only voided sales has none.
          isEmpty={(data) => data.payments.length === 0}
          emptyText="No payments on this day."
          exportLabel="Export payments CSV"
          onExport={(data) => downloadCsv(`payments-${day}.csv`, paymentRows(data.payments))}
        >
          {(data) => <PaymentsTable rows={data.payments} />}
        </ReportSection>

        <CashCountSection query={query} />
      </div>
    </div>
  )
}
