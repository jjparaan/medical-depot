import { rangeLabel } from './format'
import type { RangeValue } from './types'

interface Props {
  rangeDays: number[]
  value: RangeValue
  onChange: (range: RangeValue) => void
}

/** The configured day ranges plus All time, as a group of toggle buttons. */
export function RangeSelector({ rangeDays, value, onChange }: Props) {
  const choices: RangeValue[] = [...rangeDays, 'all']
  return (
    <div role="group" aria-label="Period" className="row range-picker">
      {choices.map((choice) => {
        const active = choice === value
        return (
          <button
            key={String(choice)}
            type="button"
            className={active ? 'btn btn-primary' : 'btn'}
            aria-pressed={active}
            onClick={() => onChange(choice)}
          >
            {rangeLabel(choice)}
          </button>
        )
      })}
    </div>
  )
}
