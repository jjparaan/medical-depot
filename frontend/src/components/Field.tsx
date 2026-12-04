import type { ReactNode } from 'react'

export const firstError = (errors: Record<string, string[]>, key: string): string | undefined => errors[key]?.[0]

interface FieldProps {
  id: string
  label: string
  error?: string
  children: ReactNode
}

/** A label, a control (pass the input as children, with the same id) and an optional error message. */
export function Field({ id, label, error, children }: FieldProps) {
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children}
      {error && (
        <span id={`${id}-error`} className="field-error">
          {error}
        </span>
      )}
    </div>
  )
}

interface CheckFieldProps {
  id: string
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
  disabled?: boolean
}

export function CheckField({ id, label, checked, onChange, disabled }: CheckFieldProps) {
  return (
    <div className="field field--check">
      <input
        id={id}
        type="checkbox"
        checked={checked}
        disabled={disabled}
        onChange={(event) => onChange(event.target.checked)}
      />
      <label htmlFor={id}>{label}</label>
    </div>
  )
}
