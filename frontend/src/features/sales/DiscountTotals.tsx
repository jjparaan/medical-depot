import type { Amounts } from './discount'
import { formatMoney } from '@/shared/lib/format'

/** The total of a discounted sale: gross, the two amounts taken off and what is paid. */
export function DiscountTotals({ amounts }: { amounts: Amounts }) {
  return (
    <dl className="discount-figures" aria-label="Sale total">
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
      <div className="price">
        <dt>To pay</dt>
        <dd>{formatMoney(amounts.net)}</dd>
      </div>
    </dl>
  )
}
