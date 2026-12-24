import { useSearchParams } from 'react-router-dom'
import { BackToDays } from './BackToDays'
import { DailySalesDay } from './DailySalesDay'
import { DailySalesRange } from './DailySalesRange'
import { isDay } from './format'
import { formatExpiryDate, todayInManila } from '@/shared/lib/format'

/**
 * The Daily sales tab. The address holds `from`, `to` and `day`, so refresh and Back keep your place: with a `day` that
 * day is shown, otherwise the range.
 */
export function DailySalesReport() {
  const [params] = useSearchParams()
  const day = params.get('day') ?? ''
  if (!isDay(day)) return <DailySalesRange />
  // The server refuses such a day, so there is nothing to load or retry.
  if (day > todayInManila()) {
    return (
      <div className="stack">
        <BackToDays />
        <h2>{formatExpiryDate(day)}</h2>
        <p>That day has not happened yet.</p>
      </div>
    )
  }
  return <DailySalesDay day={day} />
}
