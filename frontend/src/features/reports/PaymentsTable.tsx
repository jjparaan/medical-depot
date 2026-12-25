import type { PaymentRow } from './types'
import { paymentLabel } from '@/features/sales'
import { formatMoney } from '@/shared/lib/format'

/** How many sales were paid each way and what they came to, in the order the server gave. */
export function PaymentsTable({ rows }: { rows: PaymentRow[] }) {
  return (
    // The roles restate the table semantics, which the phone's card layout would otherwise drop.
    <table className="report-table" role="table" aria-label="Payments">
      <thead role="rowgroup">
        <tr role="row">
          <th role="columnheader" scope="col">Paid by</th>
          <th role="columnheader" scope="col" className="num">Sales</th>
          <th role="columnheader" scope="col" className="num">Total</th>
        </tr>
      </thead>
      <tbody role="rowgroup">
        {rows.map((row) => (
          <tr key={row.method ?? ''} role="row">
            <th role="rowheader" scope="row">{paymentLabel(row.method)}</th>
            <td role="cell" data-label="Sales" className="num">{row.salesCount}</td>
            <td role="cell" data-label="Total" className="num">{formatMoney(row.total)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}
