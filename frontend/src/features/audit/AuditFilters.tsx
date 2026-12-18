import { areaLabel } from './areas'
import type { AuditFilters as AuditFilterOptions } from './types'
import { DatePicker } from '@/shared/components/DatePicker'
import { Field } from '@/shared/components/Field'
import { todayInManila } from '@/shared/lib/format'

export interface AuditFilterValues {
  from: string
  to: string
  actorId: string
  area: string
}

interface Props {
  values: AuditFilterValues
  search: string
  options: AuditFilterOptions | undefined
  onChange: (patch: Partial<AuditFilterValues>) => void
  onSearch: (text: string) => void
}

/** The filter bar of the Audit log: a day range, a person, an area and a search box. Controlled by the page. */
export function AuditFilters({ values, search, options, onChange, onSearch }: Props) {
  const today = todayInManila()
  const dateField = (key: 'from' | 'to', label: string, min?: string, max?: string) => (
    <div className="field audit-filters__date">
      <label id={`audit-${key}-label`} htmlFor={`audit-${key}`}>
        {label}
      </label>
      <DatePicker
        id={`audit-${key}`}
        labelId={`audit-${key}-label`}
        value={values[key]}
        min={min}
        max={max}
        today={today}
        onChange={(day) => onChange({ [key]: day })}
      />
      {values[key] && (
        <button type="button" className="btn" aria-label={`Clear ${label}`} onClick={() => onChange({ [key]: '' })}>
          Clear
        </button>
      )}
    </div>
  )

  return (
    <div className="audit-filters" role="search" aria-label="Filter the audit log">
      {dateField('from', 'From', undefined, values.to || today)}
      {dateField('to', 'To', values.from || undefined, today)}
      <Field id="audit-person" label="Person">
        <select id="audit-person" value={values.actorId} onChange={(event) => onChange({ actorId: event.target.value })}>
          <option value="">All people</option>
          {options?.actors.map((actor) => (
            <option key={actor.id} value={actor.id}>
              {actor.name}
            </option>
          ))}
        </select>
      </Field>
      <Field id="audit-area" label="Area">
        <select id="audit-area" value={values.area} onChange={(event) => onChange({ area: event.target.value })}>
          <option value="">All areas</option>
          {options?.areas.map((area) => (
            <option key={area} value={area}>
              {areaLabel(area)}
            </option>
          ))}
        </select>
      </Field>
      <Field id="audit-search" label="Search the log">
        <input
          id="audit-search"
          type="search"
          placeholder="Summary, item or person"
          value={search}
          onChange={(event) => onSearch(event.target.value)}
        />
      </Field>
    </div>
  )
}
