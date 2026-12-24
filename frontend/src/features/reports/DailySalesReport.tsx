import { useSearchParams } from 'react-router-dom'
import { DailySalesDay } from './DailySalesDay'
import { DailySalesRange } from './DailySalesRange'
import { isDay } from './format'

/**
 * The Daily sales tab. The address holds `from`, `to` and `day`, so refresh and Back keep your place: with a `day` that
 * day is shown, otherwise the range.
 */
export function DailySalesReport() {
  const [params] = useSearchParams()
  const day = params.get('day') ?? ''
  return isDay(day) ? <DailySalesDay day={day} /> : <DailySalesRange />
}
