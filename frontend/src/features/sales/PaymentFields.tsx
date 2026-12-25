import { paymentLabels } from './labels'
import { changeDue, paymentErrorKeys, receivedHint } from './payment'
import type { PaymentForm } from './payment'
import type { PaymentMethod } from './types'
import { Field, firstError } from '@/shared/components/Field'
import { formatMoney } from '@/shared/lib/format'
import { useGlide } from '@/shared/lib/useGlide'

const MAX_REFERENCE_LENGTH = 60
const [METHOD_KEY, REFERENCE_KEY] = paymentErrorKeys

interface PaymentFieldsProps {
  form: PaymentForm
  /** The amount to pay, for the change: null while it is not complete, left out where no cash is being taken. */
  total?: number | null
  errors: Record<string, string[]>
  readOnly: boolean
  /** `key` is the server's name for the field that changed, so its message can be taken away; cash received has none. */
  onChange: (patch: Partial<PaymentForm>, key?: string) => void
  /** Keeps the ids, and the radios' group, apart from those of another form on the page. */
  idPrefix: string
}

/** How it was paid: one pill per method, then the cash received or the reference number. */
export function PaymentFields({ form, total, errors, readOnly, onChange, idPrefix }: PaymentFieldsProps) {
  const error = firstError(errors, METHOD_KEY)
  const errorId = `${idPrefix}-method-error`
  const change = total === undefined ? null : changeDue(form.received, total)
  const chips = useGlide<HTMLDivElement>(form.method || null)

  function choose(method: PaymentMethod) {
    if (readOnly) return
    // Cash has no reference, and only cash is counted out.
    onChange(method === 'Cash' ? { method, reference: '' } : { method, received: '' }, METHOD_KEY)
    if (method === 'Cash') onChange({}, REFERENCE_KEY)
  }

  return (
    <div className="stack">
      <fieldset className="choice-group">
        <legend>Paid by</legend>
        <div ref={chips} className="chips glide">
          {(Object.keys(paymentLabels) as PaymentMethod[]).map((method) => (
            <label key={method} className="chip chip--choice">
              <input
                type="radio"
                name={`${idPrefix}-method`}
                value={method}
                checked={form.method === method}
                // Not `disabled`, which could not take the focus an error gives it.
                aria-disabled={readOnly || undefined}
                aria-invalid={error ? true : undefined}
                aria-describedby={error ? errorId : undefined}
                onChange={() => choose(method)}
              />
              {paymentLabels[method]}
            </label>
          ))}
        </div>
        {error && (
          <span id={errorId} className="field-error">
            {error}
          </span>
        )}
      </fieldset>
      {form.method === 'Cash' && total !== undefined && (
        <div className="row row--end">
          <Field id={`${idPrefix}-received`} label="Cash received (optional)" hint={receivedHint(form.received)}>
            <input
              id={`${idPrefix}-received`}
              inputMode="decimal"
              autoComplete="off"
              readOnly={readOnly}
              value={form.received}
              onChange={(event) => onChange({ received: event.target.value })}
            />
          </Field>
          <p role="status" className="payment-change">
            {change === 'short' ? 'Not enough' : change !== null && `Change ${formatMoney(change)}`}
          </p>
        </div>
      )}
      {form.method !== '' && form.method !== 'Cash' && (
        <Field id={`${idPrefix}-reference`} label="Reference number (optional)" error={firstError(errors, REFERENCE_KEY)}>
          <input
            id={`${idPrefix}-reference`}
            autoComplete="off"
            maxLength={MAX_REFERENCE_LENGTH}
            readOnly={readOnly}
            value={form.reference}
            onChange={(event) => onChange({ reference: event.target.value }, REFERENCE_KEY)}
          />
        </Field>
      )}
    </div>
  )
}
