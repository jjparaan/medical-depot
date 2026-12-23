import type { SalesPeriod } from './types'

const periods: { label: string; value: SalesPeriod }[] = [
  { label: 'Today', value: 'today' },
  { label: '7 days', value: '7d' },
  { label: 'This month', value: 'month' },
  { label: 'All time', value: 'all' },
]

interface Props {
  /** The accessible name of the group. */
  label: string
  value: SalesPeriod
  onChange: (period: SalesPeriod) => void
}

export function PeriodChips({ label, value, onChange }: Props) {
  return (
    <div className="chips" role="group" aria-label={label}>
      {periods.map((option) => (
        <button
          key={option.value}
          type="button"
          className="chip"
          aria-pressed={value === option.value}
          onClick={() => onChange(option.value)}
        >
          {option.label}
        </button>
      ))}
    </div>
  )
}
