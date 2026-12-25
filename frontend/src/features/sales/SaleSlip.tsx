import { saleAmounts } from './discount'
import { customerLabel, discountLabels, paymentLabel } from './labels'
import type { Sale, StoreInfo } from './types'
import { formatDateTime, formatMoney } from '@/shared/lib/format'

/** The customer's sales slip. It is on the page only while printing, and is then all that is printed (see global.css). */
export function SaleSlip({ sale, store }: { sale: Sale; store: StoreInfo }) {
  const amounts = saleAmounts(sale)
  return (
    <div className="slip">
      <div className="slip__head">
        {store.storeName && <p className="slip__store">{store.storeName}</p>}
        {store.storeAddress && <p>{store.storeAddress}</p>}
        {store.storeTin && <p>TIN {store.storeTin}</p>}
      </div>
      {sale.status === 'Voided' && <p className="slip__voided">VOIDED</p>}
      <p>{formatDateTime(sale.soldAt)}</p>
      <p>Sale no. {sale.id.slice(0, 8)}</p>
      <p>Sold by {sale.soldBy}</p>
      <p>Customer: {customerLabel(sale.customerName)}</p>
      <ul className="slip__lines">
        {sale.lines.map((line, index) => (
          <li key={`${line.productId}-${index}`}>
            <span>{line.productName}</span>
            <span className="slip__row">
              <span>
                {line.quantity} × {formatMoney(line.unitPrice)}
              </span>
              <span>{formatMoney(line.quantity * line.unitPrice)}</span>
            </span>
          </li>
        ))}
      </ul>
      <p className="slip__row">
        <span>Gross</span>
        <span>{formatMoney(amounts.gross)}</span>
      </p>
      <p className="slip__row">
        <span>VAT removed</span>
        <span>{formatMoney(amounts.vatRemoved)}</span>
      </p>
      <p className="slip__row">
        <span>Discount</span>
        <span>{formatMoney(amounts.discount)}</span>
      </p>
      <p className="slip__row slip__total">
        <span>Total</span>
        <span>{formatMoney(amounts.net)}</span>
      </p>
      {sale.paymentMethod && <p>Paid by {paymentLabel(sale.paymentMethod)}</p>}
      {sale.paymentReference && <p>Reference no. {sale.paymentReference}</p>}
      {sale.discountType && (
        <div className="slip__claim">
          <p>{discountLabels[sale.discountType]} discount</p>
          <p>Name: {sale.discountName}</p>
          <p>ID number: {sale.discountIdNumber ?? '—'}</p>
          <p className="slip__signature">Signature</p>
        </div>
      )}
      <p>BIR invoice no. {sale.invoiceNumber ?? '______'}</p>
      <p className="slip__notice">This is not an official receipt.</p>
    </div>
  )
}
