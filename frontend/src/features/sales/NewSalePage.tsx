import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { flushSync } from 'react-dom'
import { Link, useNavigate } from 'react-router-dom'
import { lineTotal, MAX_QUANTITY, parsePrice, parseQuantity, PRICE_MESSAGE } from './amounts'
import { salesApi } from './api'
import {
  amountChangedWarning,
  checkDiscount,
  discountClaim,
  discountErrorKeys,
  emptyDiscountForm,
  NOTHING_ELIGIBLE_MESSAGE,
  previewLine,
  storeInfoQuery,
  sumAmounts,
  useStoreInfo,
} from './discount'
import type { DiscountForm } from './discount'
import { DiscountFields, LineDiscount } from './DiscountFields'
import { DiscountTotals } from './DiscountTotals'
import { sourceLabels } from './labels'
import { checkPayment, emptyPaymentForm, paymentClaim, paymentErrorKeys } from './payment'
import type { PaymentForm } from './payment'
import { PaymentFields } from './PaymentFields'
import type { RecordWalkInSale, Sale, SaleProductOption, WalkInSource } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { ProductPicker } from '@/shared/components/ProductPicker'
import { splitErrors } from '@/shared/lib/formErrors'
import { formatMoney } from '@/shared/lib/format'
import { newId } from '@/shared/lib/newId'
import { notify } from '@/shared/lib/notify'

const MAX_LINES = 100
const MAX_NAME_LENGTH = 120
const QUANTITY_MESSAGE = `Enter a whole number from 1 to ${MAX_QUANTITY}.`
const REFUSED_MESSAGE = 'Could not record the sale. Please try again.'
const UNCONFIRMED_MESSAGE =
  'Could not confirm that the sale was recorded. Press Record sale again: it will not be recorded twice.'
const sources: WalkInSource[] = ['WalkIn', 'Phone', 'Chat', 'Other']

interface Row {
  product: SaleProductOption
  // Text, as typed: a half-written number must stay on screen.
  quantity: string
  unitPrice: string
}

type RowErrors = { productId?: string; quantity?: string; unitPrice?: string }

interface Errors {
  fields: Record<string, string[]>
  /** By product, so that a message stays with its row when another row is removed. */
  rows: Record<string, RowErrors>
  form: string | null
}

const noErrors: Errors = { fields: {}, rows: {}, form: null }

const rowQuantity = (row: Row) => parseQuantity(row.quantity) || null // 0 is not a sale
const rowTotal = (row: Row) => lineTotal(rowQuantity(row) ?? 0, parsePrice(row.unitPrice) ?? 0)

/** What the form can tell before asking the server. */
function check(rows: Row[], claim: Record<string, string[]>): Errors | null {
  const fields: Record<string, string[]> = { ...claim }
  const byRow: Record<string, RowErrors> = {}
  if (rows.length === 0) fields.lines = ['Add at least one product.']
  if (rows.length > MAX_LINES) fields.lines = [`A sale can have at most ${MAX_LINES} products.`]
  for (const row of rows) {
    const errors: RowErrors = {}
    if (rowQuantity(row) === null) errors.quantity = QUANTITY_MESSAGE
    if (parsePrice(row.unitPrice) === null) errors.unitPrice = PRICE_MESSAGE
    if (Object.keys(errors).length > 0) byRow[row.product.id] = errors
  }
  return Object.keys(fields).length + Object.keys(byRow).length > 0 ? { fields, rows: byRow, form: null } : null
}

/** The server said no. After any other failure the sale may have been recorded all the same. */
const isRefusal = (error: unknown): error is ApiError => error instanceof ApiError && error.status < 500

/** What to say about a failure once the form, and so the way to send the same sale again, is gone. */
function leftMessage(error: unknown): string {
  if (!isRefusal(error)) return 'Could not confirm that the sale was recorded. Look for it on the Sales page before you enter it again.'
  if (error.status === 409) return `New sale: ${error.message}`
  return `The sale was not recorded: ${Object.values(error.errors).flat()[0] ?? error.message}`
}

/** The server's answer to a refused sale, with `lines[i].…` moved onto the row that was sent at position i. */
function serverErrors(error: unknown, sent: RecordWalkInSale): Errors {
  // A conflict (not enough stock, already recorded) says why in its own sentence.
  if (error instanceof ApiError && error.status === 409) return { ...noErrors, form: error.message }

  const fallback = isRefusal(error) ? REFUSED_MESSAGE : UNCONFIRMED_MESSAGE
  const rowKeys = sent.lines.flatMap((_, i) => ['productId', 'quantity', 'unitPrice'].map((field) => `lines[${i}].${field}`))
  const { fieldErrors, formMessage } = splitErrors(error, ['source', 'customerName', 'lines', ...discountErrorKeys, ...paymentErrorKeys, ...rowKeys], fallback)
  const rows: Record<string, RowErrors> = {}
  sent.lines.forEach((line, i) => {
    rows[line.productId] = {
      productId: firstError(fieldErrors, `lines[${i}].productId`),
      quantity: firstError(fieldErrors, `lines[${i}].quantity`),
      unitPrice: firstError(fieldErrors, `lines[${i}].unitPrice`),
    }
  })
  return { fields: fieldErrors, rows, form: formMessage }
}

/** Whether the recorded sale is what was sent; it is not when an earlier send got through and the form was changed after it. */
const matches = (sale: Sale, sent: RecordWalkInSale) =>
  sale.source === sent.source &&
  sale.customerName === sent.customerName &&
  sale.discountType === (sent.discount?.type ?? null) &&
  (!sent.discount || (sale.discountName === sent.discount.name && sale.discountIdNumber === sent.discount.idNumber)) &&
  sale.invoiceNumber === (sent.invoiceNumber ?? null) &&
  sale.paymentMethod === sent.paymentMethod &&
  sale.paymentReference === (sent.paymentReference ?? null) &&
  sale.lines.length === sent.lines.length &&
  sent.lines.every((line) =>
    sale.lines.some((l) => l.productId === line.productId && l.quantity === line.quantity && l.unitPrice === line.unitPrice),
  )

function announce(sale: Sale, sent: RecordWalkInSale, previewed: number) {
  const amountChanged = amountChangedWarning(sale, previewed)
  if (sale.status === 'Voided') notify.warning('This sale was already recorded and has since been voided.')
  else if (!matches(sale, sent)) notify.warning('This sale was already recorded before your last changes. The changes were not saved.')
  else if (amountChanged) notify.warning(amountChanged)
  else notify.success('Sale recorded.')
}

/** Records a sale that did not come from an inquiry. */
export function NewSalePage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  // One id per form: sending the same sale again, for example after a network error, cannot sell twice.
  const [id] = useState(newId)
  const [source, setSource] = useState<WalkInSource>('WalkIn')
  const [customerName, setCustomerName] = useState('')
  const [rows, setRows] = useState<Row[]>([])
  const [discount, setDiscount] = useState<DiscountForm>(emptyDiscountForm)
  const [payment, setPayment] = useState<PaymentForm>(emptyPaymentForm)
  const vatRegistered = useStoreInfo().data?.vatRegistered
  const [errors, setErrors] = useState<Errors>(noErrors)
  const form = useRef<HTMLFormElement>(null)
  const search = useRef<HTMLInputElement>(null)

  /** Rendered at once, so that the first field marked invalid can be found. */
  function showErrors(next: Errors) {
    flushSync(() => setErrors(next))
    form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }

  const record = useMutation({
    mutationFn: salesApi.recordWalkIn,
    // The amount to pay on screen when the sale was sent; the preview can change while the server answers.
    onMutate: () => totals.net,
    onSuccess: (sale, sent, previewed) => {
      announce(sale, sent, previewed)
      void queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error, sent) => {
      if (form.current) showErrors(serverErrors(error, sent))
      else notify.error(leftMessage(error)) // the form was left meanwhile
      // The VAT answer may have been taken back since it was read.
      if (error instanceof ApiError && error.errors['discount.type'])
        void queryClient.invalidateQueries({ queryKey: storeInfoQuery.queryKey })
      // The products sent have lost the discount since they were picked: stop previewing it for them.
      if (error instanceof ApiError && error.errors['discount.type']?.includes(NOTHING_ELIGIBLE_MESSAGE)) {
        const refused = new Set(sent.lines.map((line) => line.productId))
        setRows((current) =>
          current.map((row) =>
            refused.has(row.product.id) ? { ...row, product: { ...row.product, discountEligible: false } } : row,
          ),
        )
        void queryClient.invalidateQueries({ queryKey: ['admin', 'sales', 'product-options'] })
      }
      // Stock moved under us, or the sale may have been recorded: what is cached is out of date.
      if (!isRefusal(error) || error.status === 409) void queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    if (record.isPending) return
    const problems = check(rows, { ...checkDiscount(discount, customerName), ...checkPayment(payment) })
    if (problems) {
      showErrors(problems)
      return
    }
    setErrors(noErrors)
    record.mutate(
      {
        id,
        source,
        customerName: customerName.trim() || null,
        lines: rows.map((row) => ({
          productId: row.product.id,
          quantity: Number(row.quantity),
          unitPrice: Number(row.unitPrice),
        })),
        ...discountClaim(discount, customerName),
        ...paymentClaim(payment),
      },
      // Given here rather than to useMutation: it is not called once the form is gone, so someone who left is not pulled back.
      { onSuccess: (sale) => navigate(`/admin/sales/${sale.id}`) },
    )
  }

  /** A message about a value goes once that value is edited, and so does the form's own. */
  const clearField = (key: string) =>
    setErrors((current) => ({ ...current, form: null, fields: { ...current.fields, [key]: [] } }))

  function add(product: SaleProductOption) {
    setRows((current) => [...current, { product, quantity: '1', unitPrice: product.price.toFixed(2) }])
    clearField('lines')
    // "None of these products gets the discount." is no longer about these products.
    clearField('discount.type')
  }

  function change(productId: string, field: 'quantity' | 'unitPrice', value: string) {
    setRows((current) => current.map((row) => (row.product.id === productId ? { ...row, [field]: value } : row)))
    setErrors((current) => ({
      ...current,
      form: null,
      rows: { ...current.rows, [productId]: { ...current.rows[productId], [field]: undefined } },
    }))
  }

  function remove(productId: string) {
    const index = rows.findIndex((row) => row.product.id === productId)
    const neighbour = rows[index + 1] ?? rows[index - 1]
    flushSync(() => {
      setRows((current) => current.filter((row) => row.product.id !== productId))
      setErrors((current) => ({ ...current, form: null, rows: { ...current.rows, [productId]: {} } }))
    })
    // The row itself, not a field or button in it: no keyboard pops up and a second Enter removes nothing.
    if (neighbour) document.getElementById(`line-${neighbour.product.id}`)?.focus()
    else search.current?.focus()
  }

  const chosen = discount.type !== ''
  const amounts = rows.map((row) => previewLine(rowTotal(row), chosen && row.product.discountEligible, vatRegistered))
  const totals = sumAmounts(amounts)
  const complete = rows.length > 0 && rows.every((row) => rowQuantity(row) !== null && parsePrice(row.unitPrice) !== null)

  return (
    <form ref={form} className="stack" onSubmit={onSubmit} noValidate>
      <h1>New sale</h1>

      <div className="card form-grid form-grid--2">
        <Field id="sale-source" label="Source" error={firstError(errors.fields, 'source')}>
          <select
            id="sale-source"
            value={source}
            disabled={record.isPending}
            onChange={(event) => {
              setSource(event.target.value as WalkInSource)
              clearField('source')
            }}
          >
            {sources.map((value) => (
              <option key={value} value={value}>
                {sourceLabels[value]}
              </option>
            ))}
          </select>
        </Field>
        <Field id="sale-customer" label="Customer name (optional)" error={firstError(errors.fields, 'customerName')}>
          <input
            id="sale-customer"
            autoComplete="off"
            maxLength={MAX_NAME_LENGTH}
            readOnly={record.isPending}
            value={customerName}
            onChange={(event) => {
              setCustomerName(event.target.value)
              clearField('customerName')
              // The name on the ID follows this one until it is edited itself.
              if (discount.name === null) clearField('discount.name')
            }}
          />
        </Field>
      </div>

      <div className="card stack">
        <h2>Products</h2>
        <ProductPicker
          queryKey={['admin', 'sales', 'product-options']}
          search={salesApi.productOptions}
          describe={(product) => `${product.sku} · ${formatMoney(product.price)} · ${product.available} available`}
          taken={rows.map((row) => row.product.id)}
          takenLabel="Already on the sale"
          onPick={add}
          error={firstError(errors.fields, 'lines')}
          inputRef={search}
          readOnly={record.isPending}
        />
        {rows.length === 0 && <p className="muted">No products yet.</p>}
        {rows.map((row, index) => {
          const { product } = row
          const price = parsePrice(row.unitPrice)
          const rowErrors = errors.rows[product.id] ?? {}
          return (
            <fieldset key={product.id} id={`line-${product.id}`} tabIndex={-1} className="order-line">
              <legend>
                {product.name} ({product.sku})
              </legend>
              {rowErrors.productId && <p className="field-error">{rowErrors.productId}</p>}
              <div className="order-line__fields">
                <Field
                  id={`quantity-${product.id}`}
                  label="Quantity"
                  error={rowErrors.quantity}
                  hint={(rowQuantity(row) ?? 0) > product.available ? `Only ${product.available} available.` : undefined}
                >
                  <input
                    id={`quantity-${product.id}`}
                    inputMode="numeric"
                    autoComplete="off"
                    readOnly={record.isPending}
                    value={row.quantity}
                    onChange={(event) => change(product.id, 'quantity', event.target.value)}
                  />
                </Field>
                <Field id={`price-${product.id}`} label="Unit price" error={rowErrors.unitPrice}>
                  <input
                    id={`price-${product.id}`}
                    inputMode="decimal"
                    autoComplete="off"
                    readOnly={record.isPending}
                    value={row.unitPrice}
                    onChange={(event) => change(product.id, 'unitPrice', event.target.value)}
                  />
                </Field>
              </div>
              <div className="row row--between">
                <span>Line total {formatMoney(rowTotal(row))}</span>
                <button
                  type="button"
                  className="btn btn-danger"
                  aria-label={`Remove ${product.name}`}
                  disabled={record.isPending}
                  onClick={() => remove(product.id)}
                >
                  Remove
                </button>
              </div>
              {chosen && (
                <LineDiscount
                  amounts={amounts[index]}
                  eligible={product.discountEligible}
                  markedDown={price !== null && price < product.price}
                />
              )}
            </fieldset>
          )
        })}
        {!chosen && <p className="price order-total">Total {formatMoney(totals.net)}</p>}
      </div>

      <div className="card stack">
        <h2>Discount and invoice</h2>
        <DiscountFields
          form={discount}
          customerName={customerName.trim()}
          errors={errors.fields}
          readOnly={record.isPending}
          onChange={(patch, key) => {
            setDiscount((current) => ({ ...current, ...patch }))
            clearField(key)
          }}
        />
        {chosen && <DiscountTotals amounts={totals} />}
      </div>

      <div className="card stack">
        <h2>Payment</h2>
        <PaymentFields
          idPrefix="sale"
          form={payment}
          total={complete ? totals.net : null}
          errors={errors.fields}
          readOnly={record.isPending}
          onChange={(patch, key) => {
            setPayment((current) => ({ ...current, ...patch }))
            if (key) clearField(key)
          }}
        />
      </div>

      {/* Beside the button that was pressed: the form can be longer than the screen. */}
      {errors.form && (
        <div role="alert" className="alert alert--error">
          {errors.form}
        </div>
      )}
      <div className="row row--actions">
        <Link to="/admin/sales" className="btn">
          Cancel
        </Link>
        <button type="submit" className="btn btn-primary" disabled={record.isPending}>
          Record sale
        </button>
      </div>
    </form>
  )
}
