import { useQuery } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { salesApi } from './api'
import { ChangePaymentModal } from './ChangePaymentModal'
import { customerLabel, paymentLabel, sourceLabels } from './labels'
import { PrintSlipButton } from './PrintSlipButton'
import { SaleClaim } from './SaleClaim'
import type { Sale, SaleLine } from './types'
import { VoidSaleModal } from './VoidSaleModal'
import { useAuth } from '@/features/auth'
import { ApiError } from '@/shared/api/client'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatDateTime, formatMoney } from '@/shared/lib/format'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

type LineSortKey = 'product' | 'quantity' | 'unitPrice' | 'lineTotal'

const lineColumns: SortColumn<LineSortKey>[] = [
  { key: 'product', label: 'Product' },
  { key: 'quantity', label: 'Quantity', className: 'num' },
  { key: 'unitPrice', label: 'Unit price', className: 'num' },
  { key: 'lineTotal', label: 'Line total', className: 'num' },
]
const lineSortValues: Record<LineSortKey, (line: SaleLine) => string | number> = {
  product: (line) => line.productName,
  quantity: (line) => line.quantity,
  unitPrice: (line) => line.unitPrice,
  lineTotal: (line) => line.lineTotal,
}

const backToSales = (
  <Link to="/admin/sales" className="tap-link">
    Back to sales
  </Link>
)

export function SalePage() {
  const { id = '' } = useParams()
  return <SaleView key={id} id={id} />
}

function SaleView({ id }: { id: string }) {
  const { can } = useAuth()
  const sale = useQuery({ queryKey: ['admin', 'sales', 'sale', id], queryFn: () => salesApi.get(id) })

  const reveal = useReveal(!sale.data && !sale.isError)
  if (sale.data) {
    return (
      <div className={reveal}>
        <SaleContent sale={sale.data} />
      </div>
    )
  }
  if (!sale.isError) return <Loading label="Loading sale…" shape="form" />

  const missing = sale.error instanceof ApiError && sale.error.status === 404
  // Without the `sales` permission an older sale is a 404 as well.
  const missingMessage = can('sales') ? 'This sale does not exist.' : "This sale does not exist, or it is not one of today's sales."
  return (
    <div className="stack">
      <div role="alert" className="alert alert--error">
        {missing ? missingMessage : 'Could not load the sale. Please try again.'}
      </div>
      {backToSales}
    </div>
  )
}

function SaleContent({ sale }: { sale: Sale }) {
  const { can } = useAuth()
  const [voiding, setVoiding] = useState(false)
  const [changing, setChanging] = useState(false)
  // Null until a column is chosen: the lines are then as they were entered.
  const [lineSort, setLineSort] = useState<Sort<LineSortKey> | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  // Where focus goes when the dialog closes: its button, or the heading once the button has gone with the sale.
  const returnFocusTo = useRef<HTMLElement | null>(null)
  const voided = sale.status === 'Voided'

  return (
    <div className="stack">
      {backToSales}
      <div className="row row--between">
        <div className="row">
          <h1 ref={heading} tabIndex={-1}>
            Sale
          </h1>
          {voided && <span className="badge badge--bad">Voided</span>}
        </div>
        <div className="row">
          <PrintSlipButton sale={sale} />
          {can('sales') && !voided && (
            <button
              type="button"
              className="btn btn-danger"
              onClick={(event) => {
                returnFocusTo.current = event.currentTarget
                setVoiding(true)
              }}
            >
              Void sale
            </button>
          )}
          <Link to="/admin/sales/new" className="btn btn-primary">
            New sale
          </Link>
        </div>
      </div>

      <section className="card" aria-label="Sale summary">
        <dl className="order-summary">
          <div>
            <dt>Customer</dt>
            <dd>{customerLabel(sale.customerName)}</dd>
          </div>
          <div>
            <dt>Source</dt>
            <dd>{sourceLabels[sale.source]}</dd>
            {sale.inquiryId && can('inquiries') && (
              // The Inquiries page opens on this customer. The name travels in the history state, not in the address.
              <dd>
                <Link to="/admin/inquiries" state={{ customer: sale.customerName }} className="tap-link">
                  View inquiry
                </Link>
              </dd>
            )}
          </div>
          <div>
            <dt>Total</dt>
            <dd className="price">{formatMoney(sale.total)}</dd>
          </div>
          <SaleClaim sale={sale} />
          <div>
            <dt>Paid by</dt>
            <dd>{paymentLabel(sale.paymentMethod)}</dd>
            {sale.paymentReference && <dd>Reference no. {sale.paymentReference}</dd>}
            {can('sales') && !voided && (
              <dd>
                <button
                  type="button"
                  className="btn"
                  onClick={(event) => {
                    returnFocusTo.current = event.currentTarget
                    setChanging(true)
                  }}
                >
                  Change payment
                </button>
              </dd>
            )}
          </div>
          <div>
            <dt>Sold by</dt>
            <dd>{sale.soldBy}</dd>
          </div>
          <div>
            <dt>Sold on</dt>
            <dd>{formatDateTime(sale.soldAt)}</dd>
          </div>
          {voided && (
            <>
              <div>
                <dt>Voided by</dt>
                <dd>{sale.voidedBy}</dd>
              </div>
              <div>
                <dt>Voided on</dt>
                <dd>{sale.voidedAt && formatDateTime(sale.voidedAt)}</dd>
              </div>
              <div className="order-summary__notes">
                <dt>Reason</dt>
                <dd>{sale.voidReason}</dd>
              </div>
            </>
          )}
        </dl>
      </section>

      <h2>Products</h2>
      <SortSelect id="sale-lines-sort" columns={lineColumns} sort={lineSort} onSort={setLineSort} phoneOnly />
      <table className="report-table" role="table" aria-label="Products sold">
        <thead role="rowgroup">
          <tr role="row">
            {lineColumns.map((column) => (
              <SortableHeader key={column.key} column={column} sort={lineSort} onSort={setLineSort} />
            ))}
          </tr>
        </thead>
        <tbody role="rowgroup">
          {sortRows(sale.lines, lineSort, lineSortValues).map((line, index) => (
            // An inquiry can list a product twice, so the product alone is not a key.
            <tr key={`${line.productId}-${index}`} role="row">
              <th role="rowheader" scope="row">{line.productName}</th>
              <td role="cell" data-label="Quantity" className="num">{line.quantity}</td>
              <td role="cell" data-label="Unit price" className="num">{formatMoney(line.unitPrice)}</td>
              <td role="cell" data-label="Line total" className="num">
                {formatMoney(line.lineTotal)}
                {(line.vatRemoved > 0 || line.discountAmount > 0) && (
                  <div className="muted">
                    VAT removed {formatMoney(line.vatRemoved)} · Discount {formatMoney(line.discountAmount)}
                  </div>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      {changing && (
        <ChangePaymentModal
          sale={sale}
          returnFocusTo={returnFocusTo}
          onClose={() => {
            // The button goes when the sale turned out to be voided.
            if (!returnFocusTo.current?.isConnected) returnFocusTo.current = heading.current
            setChanging(false)
          }}
        />
      )}

      {voiding && (
        <VoidSaleModal
          sale={sale}
          returnFocusTo={returnFocusTo}
          onVoided={() => (returnFocusTo.current = heading.current)}
          onClose={() => {
            // The button also goes when the sale turned out to be voided already.
            if (!returnFocusTo.current?.isConnected) returnFocusTo.current = heading.current
            setVoiding(false)
          }}
        />
      )}
    </div>
  )
}
