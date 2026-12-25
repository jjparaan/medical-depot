import { bills, resultSentence } from './cashCount'
import type { CashCount } from './types'
import { formatDateTime, formatMoney } from '@/shared/lib/format'

/** The difference against the sales on record now, after "Sales changed after this count." */
const now = (difference: number) =>
  difference === 0
    ? 'The count now matches.'
    : `It is now ${difference < 0 ? 'short' : 'over'} by ${formatMoney(Math.abs(difference))}.`

/** An amount the sum takes off, shown with a minus sign unless it is nothing. */
const subtracted = (amount: number) => (amount > 0 ? -amount : 0)

/** A saved count in full: what was in the drawer, how the expected amount was worked out, and how the two compare. */
export function CashCountResult({ count }: { count: CashCount }) {
  const sum: [string, number, string?][] = [
    ['Starting cash', count.startingCash],
    ['Cash sales', count.cashSales],
    ['Refunds', subtracted(count.refunds)],
    ['Cash taken out', subtracted(count.cashOut), count.cashOutReason ?? undefined],
    ['Expected', count.expected],
    ['Counted', count.counted],
  ]

  return (
    <div className="stack cash-result">
      <dl className="cash-sum cash-sum--bills">
        {bills.map(({ key, value }) => (
          <div key={key}>
            <dt>
              ₱{value} × {count[key]}
            </dt>
            <dd>{formatMoney(value * count[key])}</dd>
          </div>
        ))}
        <div>
          <dt>Coins</dt>
          <dd>{formatMoney(count.coins)}</dd>
        </div>
      </dl>
      <dl className="cash-sum">
        {sum.map(([term, amount, note]) => (
          <div key={term}>
            <dt>{term}</dt>
            <dd>
              {formatMoney(amount)}
              {note && <span className="cash-sum__note muted">{note}</span>}
            </dd>
          </div>
        ))}
      </dl>
      <p className={`alert cash-result__verdict ${count.difference === 0 ? 'alert--success' : 'alert--info'}`}>
        {resultSentence(count.difference)}
      </p>
      {count.salesChanged && <p className="alert alert--info">Sales changed after this count. {now(count.differenceNow)}</p>}
      <p className="muted">
        Counted by {count.countedBy}, <time dateTime={count.countedAt}>{formatDateTime(count.countedAt)}</time>
      </p>
    </div>
  )
}
