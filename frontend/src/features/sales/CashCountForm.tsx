import { useMutation } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { salesApi } from './api'
import {
  bills,
  cashCountInput,
  cashCountKeys,
  checkCashCount,
  countedTotal,
  MAX_REASON_LENGTH,
  readAmount,
  readBills,
  typedNumber,
} from './cashCount'
import type { CashCountFields } from './cashCount'
import type { CashCount } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { splitErrors } from '@/shared/lib/formErrors'
import { formatMoney } from '@/shared/lib/format'

const FALLBACK_MESSAGE = 'Could not save the count. Please try again.'
const COUNTED_ID = 'cash-counted'

interface CashCountFormProps {
  /** The day being counted, as the server gave it. */
  date: string
  /** The attempt a recount replaces; null for the first count of the day. */
  replaces: number | null
  /** Read once: what is typed afterwards is the form's own. */
  initial: CashCountFields
  /** The server's sentence about a count that was refused, when the form stays. */
  message: string | null
  onSaved: (count: CashCount) => void
  onConflict: (message: string) => Promise<void>
  /** Only when there is a saved count to go back to. */
  onCancel?: () => void
}

/** Counts the drawer. The expected amount is not here on purpose: count first. */
export function CashCountForm({ date, replaces, initial, message, onSaved, onConflict, onCancel }: CashCountFormProps) {
  const [fields, setFields] = useState(initial)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formMessage, setFormMessage] = useState<string | null>(null)
  const form = useRef<HTMLFormElement>(null)

  /** Rendered at once, so that the first field marked invalid can be found. */
  function showErrors(next: Record<string, string[]>, text: string | null = null) {
    flushSync(() => {
      setErrors(next)
      setFormMessage(text)
    })
    form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }

  const record = useMutation({
    mutationFn: salesApi.saveCashCount,
    onSuccess: onSaved,
    onError: async (error) => {
      // Someone else counted, or the day changed: the page reads the count again and says which.
      if (error instanceof ApiError && error.status === 409) return onConflict(error.message)
      const split = splitErrors(error, cashCountKeys, FALLBACK_MESSAGE)
      showErrors(split.fieldErrors, split.formMessage)
    },
  })

  function set(key: keyof CashCountFields, value: string) {
    setFields((current) => ({ ...current, [key]: value }))
    // With no cash taken out, no reason is asked for.
    const noReasonNeeded = key === 'cashOut' && readAmount(value) === 0
    setErrors((current) => ({ ...current, [key]: [], ...(noReasonNeeded ? { cashOutReason: [] } : {}) }))
    setFormMessage(null)
  }

  const input = (key: keyof CashCountFields, inputMode: 'numeric' | 'decimal') => (
    <input
      id={`cash-${key}`}
      inputMode={inputMode}
      autoComplete="off"
      readOnly={record.isPending}
      value={fields[key]}
      onChange={(event) => {
        const typed = typedNumber(inputMode, event.target.value)
        if (typed !== null) set(key, typed)
      }}
    />
  )
  const field = (key: keyof CashCountFields, label: string, inputMode: 'numeric' | 'decimal', className?: string) => (
    <Field id={`cash-${key}`} label={label} error={firstError(errors, key)} className={className}>
      {input(key, inputMode)}
    </Field>
  )

  const total = countedTotal(fields)
  const shown = formMessage ?? message

  return (
    <form
      ref={form}
      className="card stack"
      noValidate
      // Enter in a field does not save: a half-typed count would be saved, and saving shows the expected amount.
      onKeyDown={(event) => {
        if (event.key === 'Enter' && event.target instanceof HTMLInputElement) event.preventDefault()
      }}
      onSubmit={(event) => {
        event.preventDefault()
        if (record.isPending) return
        const problems = checkCashCount(fields)
        showErrors(problems)
        if (Object.keys(problems).length === 0) record.mutate(cashCountInput(fields, date, replaces))
      }}
    >
      <div className="cash-count__columns">
        <div className="stack">
          {bills.map(({ key, value }) => {
            const quantity = readBills(fields[key])
            return (
              <div key={key} className="cash-line">
                {field(key, `₱${value}`, 'numeric', 'cash-line__field')}
                <span className="cash-line__total">{quantity === null ? '—' : formatMoney(quantity * value)}</span>
              </div>
            )
          })}
          <div className="cash-line">
            {field('coins', 'Coins', 'decimal', 'cash-line__field')}
            <span className="cash-line__total">
              {readAmount(fields.coins) === null ? '—' : formatMoney(readAmount(fields.coins)!)}
            </span>
          </div>
        </div>
        <div className="stack">
          {field('startingCash', 'Starting cash', 'decimal')}
          {field('cashOut', 'Cash taken out today', 'decimal')}
          <Field id="cash-cashOutReason" label="What it was for" error={firstError(errors, 'cashOutReason')}>
            <input
              id="cash-cashOutReason"
              autoComplete="off"
              maxLength={MAX_REASON_LENGTH}
              readOnly={record.isPending}
              value={fields.cashOutReason}
              onChange={(event) => set('cashOutReason', event.target.value)}
            />
          </Field>
        </div>
      </div>

      <div className="cash-count__total">
        <span id={COUNTED_ID}>Counted</span>
        <p role="status" aria-labelledby={COUNTED_ID}>
          {total === null ? '—' : formatMoney(total)}
        </p>
      </div>
      {shown && (
        <div role="alert" className="alert alert--error">
          {shown}
        </div>
      )}
      <div className="row row--actions">
        {onCancel && (
          <button type="button" className="btn" disabled={record.isPending} onClick={onCancel}>
            Cancel
          </button>
        )}
        <button type="submit" className="btn btn-primary" disabled={record.isPending}>
          Save count
        </button>
      </div>
    </form>
  )
}
