import { saleAmounts } from './discount'
import { discountLabels } from './labels'
import type { Sale } from './types'
import { formatMoney } from '@/shared/lib/format'

/** The discount figures, the claimant and the invoice number of a recorded sale, as entries of a description list. */
export function SaleClaim({ sale }: { sale: Sale }) {
  const amounts = saleAmounts(sale)
  return (
    <>
      {sale.discountType && (
        <>
          <div>
            <dt>Gross</dt>
            <dd>{formatMoney(amounts.gross)}</dd>
          </div>
          <div>
            <dt>VAT removed</dt>
            <dd>{formatMoney(amounts.vatRemoved)}</dd>
          </div>
          <div>
            <dt>Discount</dt>
            <dd>{formatMoney(amounts.discount)}</dd>
          </div>
          <div>
            <dt>{discountLabels[sale.discountType]} discount</dt>
            <dd>{sale.discountName}</dd>
          </div>
          <div>
            <dt>ID number</dt>
            <dd>{sale.discountIdNumber ?? '—'}</dd>
          </div>
        </>
      )}
      {sale.invoiceNumber && (
        <div>
          <dt>BIR invoice no.</dt>
          <dd>{sale.invoiceNumber}</dd>
        </div>
      )}
    </>
  )
}
