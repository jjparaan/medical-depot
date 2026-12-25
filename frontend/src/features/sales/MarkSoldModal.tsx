import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { RefObject } from 'react'
import { flushSync } from 'react-dom'
import { lineTotal, MAX_QUANTITY, parsePrice, parseQuantity, PRICE_MESSAGE } from './amounts'
import { salesApi } from './api'
import {
  amountChangedWarning,
  checkDiscount,
  discountClaim,
  discountErrorKeys,
  emptyDiscountForm,
  previewLine,
  storeInfoQuery,
  sumAmounts,
  useStoreInfo,
} from './discount'
import type { DiscountForm } from './discount'
import { DiscountFields, LineDiscount } from './DiscountFields'
import { DiscountTotals } from './DiscountTotals'
import { checkPayment, emptyPaymentForm, paymentClaim, paymentErrorKeys } from './payment'
import type { PaymentForm } from './payment'
import { PaymentFields } from './PaymentFields'
import type { SaleDraft } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { formatMoney } from '@/shared/lib/format'
import { splitErrors } from '@/shared/lib/formErrors'
import { notify } from '@/shared/lib/notify'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

const TITLE_ID = 'mark-sold-title'
const QUANTITY_MESSAGE = `Enter a whole number from 0 to ${MAX_QUANTITY}.`
const FALLBACK_MESSAGE = 'Could not record the sale. Please try again.'

interface MarkSoldModalProps {
  inquiryId: string
  customerName: string
  onClose: () => void
  returnFocusTo?: RefObject<HTMLElement | null>
}

/** What the person typed for one line; kept as text so a half-typed or invalid value is shown, not silently rewritten. */
type Row = { quantity: string; unitPrice: string }

/** The "Mark as sold" dialog: confirm or adjust each inquiry line's quantity and price, then record the sale. Shows no cost prices. */
export function MarkSoldModal({ inquiryId, customerName, onClose, returnFocusTo }: MarkSoldModalProps) {
  const draft = useQuery({ queryKey: ['admin', 'sales', 'draft', inquiryId], queryFn: () => salesApi.draft(inquiryId), staleTime: 0, gcTime: 0 })

  const reveal = useReveal(draft.isPending)

  return (
    <Modal labelledBy={TITLE_ID} onClose={onClose} returnFocusTo={returnFocusTo}>
      <h2 id={TITLE_ID}>Mark as sold: {customerName}</h2>
      {draft.isPending && <Loading label="Loading…" shape="form" items={3} />}
      {draft.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the sale details.
        </div>
      )}
      {draft.data && (
        <div className={reveal}>
          <SaleForm inquiryId={inquiryId} customerName={customerName} draft={draft.data} onClose={onClose} />
        </div>
      )}
      {!draft.data && (
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose}>
            Cancel
          </button>
        </div>
      )}
    </Modal>
  )
}

interface SaleFormProps {
  inquiryId: string
  customerName: string
  draft: SaleDraft
  onClose: () => void
}

function SaleForm({ inquiryId, customerName, draft, onClose }: SaleFormProps) {
  const queryClient = useQueryClient()
  const [rows, setRows] = useState<Row[]>(() =>
    draft.items.map((item) => ({ quantity: String(item.quantity), unitPrice: item.unitPrice.toFixed(2) })),
  )
  const [serverErrors, setServerErrors] = useState<Record<string, string[]>>({})
  const [formMessage, setFormMessage] = useState<string | null>(null)
  const [discount, setDiscount] = useState<DiscountForm>(emptyDiscountForm)
  const vatRegistered = useStoreInfo().data?.vatRegistered
  const [payment, setPayment] = useState<PaymentForm>(emptyPaymentForm)
  const form = useRef<HTMLFormElement>(null)

  const parsed = rows.map((row) => ({ quantity: parseQuantity(row.quantity), unitPrice: parsePrice(row.unitPrice) }))
  const valid = parsed.every((p) => p.quantity !== null && p.unitPrice !== null)
  const anySold = parsed.some((p) => (p.quantity ?? 0) > 0)
  const chosen = discount.type !== ''
  const amounts = parsed.map((p, i) =>
    previewLine(lineTotal(p.quantity ?? 0, p.unitPrice ?? 0), chosen && draft.items[i].discountEligible, vatRegistered),
  )
  const totals = sumAmounts(amounts)

  const record = useMutation({
    // Every row is sent, zero quantities included, so the server's `lines[i]` keys match the rows shown.
    mutationFn: () =>
      salesApi.record(
        inquiryId,
        draft.items.map((item, i) => ({
          inquiryItemId: item.inquiryItemId,
          quantity: parsed[i].quantity ?? 0,
          unitPrice: parsed[i].unitPrice ?? 0,
        })),
        { ...discountClaim(discount, customerName), ...paymentClaim(payment) },
      ),
    // The amount to pay on screen when the sale was sent; the preview can change while the server answers.
    onMutate: () => totals.net,
    onSuccess: async (sale, _sent, previewed) => {
      const amountChanged = amountChangedWarning(sale, previewed)
      if (amountChanged) notify.warning(amountChanged)
      else notify.success('Sale recorded.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      onClose()
    },
    onError: (error) => {
      // A 409 (not enough stock, already sold) carries its sentence as the error message.
      if (error instanceof ApiError && error.status === 409) {
        // Stock or the inquiry's state changed under us: refresh anything cached (a stale Sold row, the draft).
        void queryClient.invalidateQueries({ queryKey: ['admin'] })
        setServerErrors({})
        setFormMessage(error.message || FALLBACK_MESSAGE)
        return
      }
      // Row keys are rendered next to their inputs; anything else (notably the form-level `lines` key) becomes the alert.
      const keys = draft.items.flatMap((_, i) => [`lines[${i}].quantity`, `lines[${i}].unitPrice`])
      const split = splitErrors(error, [...keys, ...discountErrorKeys, ...paymentErrorKeys], FALLBACK_MESSAGE)
      // The VAT answer may have been taken back since it was read.
      // The same goes for which products get the discount, which the draft says.
      if (split.fieldErrors['discount.type']) {
        void queryClient.invalidateQueries({ queryKey: storeInfoQuery.queryKey })
        void queryClient.invalidateQueries({ queryKey: ['admin', 'sales', 'draft', inquiryId] })
      }
      setServerErrors(split.fieldErrors)
      setFormMessage(split.formMessage)
    },
  })

  function set(index: number, field: keyof Row, value: string) {
    setRows((current) => current.map((row, i) => (i === index ? { ...row, [field]: value } : row)))
    // The server's messages were about the old values: stop showing them once a field is edited.
    setFormMessage(null)
    setServerErrors((current) => {
      const next = { ...current }
      delete next[`lines[${index}].${field}`]
      return next
    })
  }

  return (
    <form
      ref={form}
      className="stack"
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        const problems = { ...checkDiscount(discount, customerName), ...checkPayment(payment) }
        // Rendered at once, so that the first field marked invalid can be found.
        flushSync(() => {
          setServerErrors(problems)
          setFormMessage(null)
        })
        if (Object.keys(problems).length > 0) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
        else record.mutate()
      }}
    >
      {draft.items.map((item, i) => {
        const { quantity, unitPrice } = parsed[i]
        const quantityError = quantity === null ? QUANTITY_MESSAGE : firstError(serverErrors, `lines[${i}].quantity`)
        const priceError = unitPrice === null ? PRICE_MESSAGE : firstError(serverErrors, `lines[${i}].unitPrice`)
        const overStock = quantity !== null && quantity > item.onHand
        return (
          <fieldset key={item.inquiryItemId} className="sale-line">
            <legend>{item.productName}</legend>
            <Field
              id={`sale-quantity-${i}`}
              label={`Quantity for ${item.productName}`}
              error={quantityError}
              hint={overStock ? `Only ${item.onHand} on hand.` : undefined}
            >
              <input
                id={`sale-quantity-${i}`}
                inputMode="numeric"
                autoComplete="off"
                value={rows[i].quantity}
                onChange={(event) => set(i, 'quantity', event.target.value)}
              />
            </Field>
            <Field id={`sale-price-${i}`} label={`Unit price for ${item.productName}`} error={priceError}>
              <input
                id={`sale-price-${i}`}
                inputMode="decimal"
                autoComplete="off"
                value={rows[i].unitPrice}
                onChange={(event) => set(i, 'unitPrice', event.target.value)}
              />
            </Field>
            <p className="sale-line__total">
              Line total <strong>{formatMoney(lineTotal(quantity ?? 0, unitPrice ?? 0))}</strong>
            </p>
            {chosen && (
              <LineDiscount
                amounts={amounts[i]}
                eligible={item.discountEligible}
                markedDown={unitPrice !== null && unitPrice < item.unitPrice}
              />
            )}
          </fieldset>
        )
      })}
      <DiscountFields
        form={discount}
        customerName={customerName}
        errors={serverErrors}
        readOnly={record.isPending}
        onChange={(patch, key) => {
          setDiscount((current) => ({ ...current, ...patch }))
          setFormMessage(null)
          setServerErrors((current) => ({ ...current, [key]: [] }))
        }}
      />
      {chosen ? (
        <DiscountTotals amounts={totals} />
      ) : (
        <p>
          <strong>Total {formatMoney(totals.net)}</strong>
        </p>
      )}
      <PaymentFields
        idPrefix="sold"
        form={payment}
        total={valid && anySold ? totals.net : null}
        errors={serverErrors}
        readOnly={record.isPending}
        onChange={(patch, key) => {
          setPayment((current) => ({ ...current, ...patch }))
          if (!key) return
          setFormMessage(null)
          setServerErrors((current) => ({ ...current, [key]: [] }))
        }}
      />
      {formMessage && (
        <div role="alert" className="alert alert--error">
          {formMessage}
        </div>
      )}
      <div className="row row--actions">
        <button type="button" className="btn" onClick={onClose} disabled={record.isPending}>
          Cancel
        </button>
        <button type="submit" className="btn btn-primary" disabled={!valid || !anySold || record.isPending}>
          Record sale
        </button>
      </div>
    </form>
  )
}
