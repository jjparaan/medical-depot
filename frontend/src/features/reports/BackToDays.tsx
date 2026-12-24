import { Link, useSearchParams } from 'react-router-dom'

/** From one day back to the range it was opened from. */
export function BackToDays() {
  const [params] = useSearchParams()
  const range = new URLSearchParams(params)
  range.delete('day')
  return (
    <div className="daily-report__back">
      <Link to={{ search: `?${range}` }} className="tap-link">Back to all days</Link>
    </div>
  )
}
