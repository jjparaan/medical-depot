import { rangeLabel } from './format'
import type { RangeValue } from './types'
import { useGlide } from '@/shared/lib/useGlide'

interface Props {
  rangeDays: number[]
  value: RangeValue
  onChange: (range: RangeValue) => void
}

/** The configured day ranges plus All time, as a group of toggle buttons. */
export function RangeSelector({ rangeDays, value, onChange }: Props) {
  const choices: RangeValue[] = [...rangeDays, 'all']
  const buttons = useGlide<HTMLDivElement>(value)
  return (
    <div ref={buttons} role="group" aria-label="Period" className="row range-picker glide">
      {choices.map((choice) => (
        <button key={String(choice)} type="button" className="btn" aria-pressed={choice === value} onClick={() => onChange(choice)}>
          {rangeLabel(choice)}
        </button>
      ))}
    </div>
  )
}
