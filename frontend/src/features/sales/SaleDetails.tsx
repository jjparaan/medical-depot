import { useRef, useState } from 'react'
import { paymentLabel } from './labels'
import { PrintSlipButton } from './PrintSlipButton'
import { SaleClaim } from './SaleClaim'
import type { Sale } from './types'
import { VoidSaleModal } from './VoidSaleModal'
import { useAuth } from '@/features/auth'
import { formatDateTime, formatMoney } from '@/shared/lib/format'

/** A completed sale as shown on its inquiry: the lines, the total, who sold it and when, and (with the `sales` permission) a way to void it. */
export function SaleDetails({ sale }: { sale: Sale }) {
  const { can } = useAuth()
  const [voiding, setVoiding] = useState(false)
  const voidButton = useRef<HTMLButtonElement>(null)

  return (
    <div className="stack sale-details" aria-label="Sale details">
      <ul>
        {sale.lines.map((line) => (
          <li key={line.productId} className="row">
            <span>
              {line.quantity} × {line.productName}
            </span>
            <span className="muted">{formatMoney(line.unitPrice)} each</span>
            <span>{formatMoney(line.lineTotal)}</span>
          </li>
        ))}
      </ul>
      <p>
        <strong>Total {formatMoney(sale.total)}</strong>
      </p>
      <p>
        Paid by {paymentLabel(sale.paymentMethod)}
        {sale.paymentReference && ` · Reference no. ${sale.paymentReference}`}
      </p>
      {(sale.discountType || sale.invoiceNumber) && (
        <dl className="discount-figures">
          <SaleClaim sale={sale} />
        </dl>
      )}
      <p className="muted">
        Sold by {sale.soldBy} on {formatDateTime(sale.soldAt)}
      </p>
      <div className="row">
        <PrintSlipButton sale={sale} />
        {can('sales') && (
          <button ref={voidButton} type="button" className="btn" onClick={() => setVoiding(true)}>
            Void sale
          </button>
        )}
      </div>
      {voiding && <VoidSaleModal sale={sale} onClose={() => setVoiding(false)} returnFocusTo={voidButton} />}
    </div>
  )
}
