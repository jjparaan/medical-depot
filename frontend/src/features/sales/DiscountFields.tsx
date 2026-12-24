import { discountErrorKeys, MARKED_DOWN_MESSAGE, VAT_UNANSWERED_MESSAGE, useStoreInfo } from './discount'
import type { Amounts, DiscountForm } from './discount'
import { discountLabels } from './labels'
import type { DiscountType } from './types'
import { Field, firstError } from '@/shared/components/Field'
import { formatMoney } from '@/shared/lib/format'

const MAX_NAME_LENGTH = 120
const MAX_NUMBER_LENGTH = 40
const [TYPE_KEY, NAME_KEY, ID_KEY, INVOICE_KEY] = discountErrorKeys

interface DiscountFieldsProps {
  form: DiscountForm
  customerName: string
  errors: Record<string, string[]>
  readOnly: boolean
  /** `key` is the server's name for the field that changed, so its message can be taken away. */
  onChange: (patch: Partial<DiscountForm>, key: string) => void
}

/** The senior/PWD discount and the BIR invoice number, as both sale forms ask for them. */
export function DiscountFields({ form, customerName, errors, readOnly, onChange }: DiscountFieldsProps) {
  const store = useStoreInfo()
  const vatRegistered = store.data?.vatRegistered
  const hint =
    vatRegistered === null ? VAT_UNANSWERED_MESSAGE : store.isError ? 'Could not load the store details.' : undefined

  return (
    <div className="form-grid form-grid--2">
      <Field id="sale-discount" label="Discount" hint={hint} error={firstError(errors, TYPE_KEY)}>
        <select
          id="sale-discount"
          value={form.type}
          // A discount already chosen can always be taken back.
          disabled={readOnly || (vatRegistered == null && form.type === '')}
          onChange={(event) => onChange({ type: event.target.value as DiscountType | '' }, TYPE_KEY)}
        >
          <option value="">None</option>
          {Object.entries(discountLabels).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
      </Field>
      <Field id="sale-invoice" label="BIR invoice no. (optional)" error={firstError(errors, INVOICE_KEY)}>
        <input
          id="sale-invoice"
          autoComplete="off"
          maxLength={MAX_NUMBER_LENGTH}
          readOnly={readOnly}
          value={form.invoiceNumber}
          onChange={(event) => onChange({ invoiceNumber: event.target.value }, INVOICE_KEY)}
        />
      </Field>
      {form.type && (
        <>
          <Field id="discount-name" label="Name on ID" error={firstError(errors, NAME_KEY)}>
            <input
              id="discount-name"
              autoComplete="off"
              maxLength={MAX_NAME_LENGTH}
              readOnly={readOnly}
              value={form.name ?? customerName}
              onChange={(event) => onChange({ name: event.target.value }, NAME_KEY)}
            />
          </Field>
          <Field id="discount-id" label="ID number" error={firstError(errors, ID_KEY)}>
            <input
              id="discount-id"
              autoComplete="off"
              maxLength={MAX_NUMBER_LENGTH}
              readOnly={readOnly}
              value={form.idNumber}
              onChange={(event) => onChange({ idNumber: event.target.value }, ID_KEY)}
            />
          </Field>
        </>
      )}
    </div>
  )
}

/** Under a line of a discounted sale: its figures, or that it gets none, and a warning about a price already marked down. */
export function LineDiscount({ amounts, eligible, markedDown }: { amounts: Amounts; eligible: boolean; markedDown: boolean }) {
  if (!eligible) return <p className="muted">No discount</p>
  return (
    <>
      <p>
        VAT removed {formatMoney(amounts.vatRemoved)} · Discount {formatMoney(amounts.discount)} · Amount{' '}
        {formatMoney(amounts.net)}
      </p>
      {markedDown && <p className="alert alert--info">{MARKED_DOWN_MESSAGE}</p>}
    </>
  )
}
