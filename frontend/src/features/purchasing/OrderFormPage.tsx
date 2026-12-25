import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { flushSync } from 'react-dom'
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom'
import { purchasingApi } from './api'
import type { Order, OrderInput, ProductOption } from './types'
import { ApiError } from '@/shared/api/client'
import { DatePicker } from '@/shared/components/DatePicker'
import { Field, firstError } from '@/shared/components/Field'
import { ProductPicker } from '@/shared/components/ProductPicker'
import { splitErrors } from '@/shared/lib/formErrors'
import { formatMoney, todayInManila } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

const MAX_QUANTITY = 1_000_000
const MAX_LINES = 100
const fallbackMessage = 'Could not save the order.'

interface DraftLine {
  productId: string
  name: string
  sku: string
  // Text, as typed: a half-written number must stay on screen.
  quantity: string
  unitCost: string
}

type LineErrors = { productId?: string; quantity?: string; unitCost?: string }

interface Errors {
  fields: Record<string, string[]>
  /** By product, so that a message stays with its line when another line is removed. */
  lines: Record<string, LineErrors>
  form: string | null
}

const noErrors: Errors = { fields: {}, lines: {}, form: null }

const validQuantity = (text: string) => {
  const value = Number(text)
  return Number.isInteger(value) && value >= 1 && value <= MAX_QUANTITY
}
const validCost = (text: string) => text.trim() !== '' && Number.isFinite(Number(text)) && Number(text) >= 0
const lineTotal = (line: DraftLine) =>
  validQuantity(line.quantity) && validCost(line.unitCost) ? Number(line.quantity) * Number(line.unitCost) : 0

/** What the form can tell before asking the server: the values the request could not even carry. */
function check(supplierId: string, lines: DraftLine[]): Errors | null {
  const fields: Record<string, string[]> = {}
  const byLine: Record<string, LineErrors> = {}
  if (!supplierId) fields.supplierId = ['Choose a supplier.']
  if (lines.length === 0 || lines.length > MAX_LINES) fields.lines = ['Add 1 to 100 lines.']
  for (const line of lines) {
    const errors: LineErrors = {}
    if (!validQuantity(line.quantity)) errors.quantity = 'Quantity must be a whole number from 1 to 1,000,000.'
    if (!validCost(line.unitCost)) errors.unitCost = 'Enter a unit cost of 0 or more.'
    if (Object.keys(errors).length > 0) byLine[line.productId] = errors
  }
  return Object.keys(fields).length + Object.keys(byLine).length > 0 ? { fields, lines: byLine, form: null } : null
}

/** The server's answer to a refused save, with `lines[i].…` moved onto the line that was sent at position i. */
function serverErrors(error: unknown, sent: OrderInput): Errors {
  // A conflict says why in its own sentence (for example the order was cancelled meanwhile).
  if (error instanceof ApiError && error.status === 409) return { ...noErrors, form: error.message }

  const lineKeys = sent.lines.flatMap((_, i) => ['productId', 'quantity', 'unitCost'].map((field) => `lines[${i}].${field}`))
  const { fieldErrors, formMessage } = splitErrors(error, ['supplierId', 'expectedOn', 'notes', 'lines', ...lineKeys], fallbackMessage)
  const lines: Record<string, LineErrors> = {}
  sent.lines.forEach((line, i) => {
    lines[line.productId] = {
      productId: firstError(fieldErrors, `lines[${i}].productId`),
      quantity: firstError(fieldErrors, `lines[${i}].quantity`),
      unitCost: firstError(fieldErrors, `lines[${i}].unitCost`),
    }
  })
  return { fields: fieldErrors, lines, form: formMessage }
}

/** A new draft order, or the editing of one. */
export function OrderFormPage() {
  const { id } = useParams()
  return id ? <EditOrder key={id} id={id} /> : <OrderForm />
}

function EditOrder({ id }: { id: string }) {
  // Always read afresh, never from the cache: the form starts from what is read here.
  const order = useQuery({ queryKey: ['admin', 'purchase-order', id, 'edit'], queryFn: () => purchasingApi.order(id), gcTime: 0 })
  // The form keeps the order it started from; a later refetch must not swap it for another screen mid-edit.
  const [initial, setInitial] = useState<Order | null>(null)
  if (!initial && order.data) setInitial(order.data)

  const reveal = useReveal(!initial && !order.isError)
  if (!initial) {
    if (order.isError) {
      const missing = order.error instanceof ApiError && order.error.status === 404
      return (
        <div role="alert" className="alert alert--error">
          {missing ? 'This order does not exist.' : 'Could not load the order. Please try again.'}
        </div>
      )
    }
    return <Loading label="Loading order…" shape="form" />
  }
  // Only a draft has lines to edit.
  if (initial.status !== 'Draft') return <Navigate to={`/admin/purchasing/orders/${id}`} replace />
  return (
    <div className={reveal}>
      <OrderForm order={initial} />
    </div>
  )
}

function OrderForm({ order }: { order?: Order }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [supplierId, setSupplierId] = useState(order?.supplierId ?? '')
  const [expectedOn, setExpectedOn] = useState(order?.expectedOn ?? '')
  const [notes, setNotes] = useState(order?.notes ?? '')
  const [lines, setLines] = useState<DraftLine[]>(
    () =>
      order?.lines.map((line) => ({
        productId: line.productId,
        name: line.productName,
        sku: line.sku,
        quantity: String(line.quantity),
        unitCost: String(line.unitCost),
      })) ?? [],
  )
  const [errors, setErrors] = useState<Errors>(noErrors)
  const form = useRef<HTMLFormElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const dateButton = useRef<HTMLButtonElement>(null)

  function clearDate() {
    setExpectedOn('')
    // The clear button goes with the date.
    dateButton.current?.focus()
  }

  const suppliers = useQuery({ queryKey: ['admin', 'suppliers'], queryFn: purchasingApi.suppliers })
  const active = suppliers.data?.filter((supplier) => supplier.isActive) ?? []
  const chosen = active.some((supplier) => supplier.id === supplierId) ? supplierId : ''
  // A draft can outlive its supplier: say so, rather than leave the select mysteriously empty.
  const inactive = suppliers.data?.find((supplier) => supplier.id === supplierId && !supplier.isActive)

  const save = useMutation({
    mutationFn: (input: OrderInput) => (order ? purchasingApi.updateOrder(order.id, input) : purchasingApi.createOrder(input)),
    onSuccess: (saved) => {
      // The server accepts an edit of a placed order but keeps its supplier and lines, so it must not read as saved.
      if (order && saved.status !== 'Draft') notify.warning('This order was placed meanwhile: your supplier and line changes were not saved.')
      else notify.success('Order saved.')
      void queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error, sent) => {
      setErrors(serverErrors(error, sent))
      // Someone else changed the order, so what is cached about it is out of date.
      if (error instanceof ApiError && error.status === 409) void queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const problems = check(chosen, lines)
    // Rendered at once, so that the first field marked invalid can be found.
    flushSync(() => setErrors(problems ?? noErrors))
    if (problems) {
      form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
      return
    }
    save.mutate(
      {
        supplierId: chosen,
        expectedOn: expectedOn || null,
        notes: notes.trim() || null,
        lines: lines.map((line) => ({ productId: line.productId, quantity: Number(line.quantity), unitCost: Number(line.unitCost) })),
      },
      // Given here rather than to useMutation: it is not called once the form is gone, so someone who left is not pulled back.
      { onSuccess: (saved) => navigate(`/admin/purchasing/orders/${saved.id}`) },
    )
  }

  function remove(productId: string) {
    const index = lines.findIndex((line) => line.productId === productId)
    const neighbour = lines[index + 1] ?? lines[index - 1]
    flushSync(() => {
      setLines((current) => current.filter((line) => line.productId !== productId))
      setErrors((current) => {
        const rest = { ...current.lines }
        delete rest[productId]
        return { ...current, lines: rest }
      })
    })
    // The line itself, not a field or button in it: no keyboard pops up and a second Enter removes nothing.
    if (neighbour) document.getElementById(`line-${neighbour.productId}`)?.focus()
    else search.current?.focus()
  }

  const add = (product: ProductOption) =>
    setLines((current) => [
      ...current,
      { productId: product.id, name: product.name, sku: product.sku, quantity: '1', unitCost: String(product.costPrice) },
    ])
  const change = (productId: string, values: Partial<DraftLine>) =>
    setLines((current) => current.map((line) => (line.productId === productId ? { ...line, ...values } : line)))
  const error = (key: string) => firstError(errors.fields, key)
  const total = lines.reduce((sum, line) => sum + lineTotal(line), 0)

  return (
    <form ref={form} className="stack" onSubmit={onSubmit} noValidate>
      <h1>{order ? `Edit ${order.number}` : 'New order'}</h1>
      {errors.form && (
        <div role="alert" className="alert alert--error">
          {errors.form}
        </div>
      )}

      <div className="card stack">
        <div className="form-grid form-grid--2">
          <div>
            <Field
              id="order-supplier"
              label="Supplier"
              error={error('supplierId')}
              hint={inactive && `${inactive.name} is inactive. Choose another supplier.`}
            >
              <select id="order-supplier" value={chosen} onChange={(event) => setSupplierId(event.target.value)} disabled={!suppliers.data}>
                <option value="">Choose a supplier</option>
                {active.map((supplier) => (
                  <option key={supplier.id} value={supplier.id}>
                    {supplier.name}
                  </option>
                ))}
              </select>
            </Field>
            {suppliers.isError && (
              <p role="alert" className="field-error">
                Could not load the suppliers.
              </p>
            )}
            {suppliers.data && active.length === 0 && (
              <Link to="/admin/purchasing/suppliers" className="tap-link">
                Add a supplier first
              </Link>
            )}
          </div>

          <div className="field">
            <label id="order-expected-label" htmlFor="order-expected">
              Expected date
            </label>
            <DatePicker
              id="order-expected"
              labelId="order-expected-label"
              value={expectedOn}
              onChange={setExpectedOn}
              today={todayInManila()}
              buttonRef={dateButton}
            />
            {expectedOn && (
              <button type="button" className="btn" onClick={clearDate}>
                Clear expected date
              </button>
            )}
            {error('expectedOn') && <span className="field-error">{error('expectedOn')}</span>}
          </div>
        </div>

        <Field id="order-notes" label="Notes" error={error('notes')}>
          <textarea id="order-notes" value={notes} onChange={(event) => setNotes(event.target.value)} />
        </Field>
      </div>

      <div className="card stack">
        <h2>Products</h2>
        <ProductPicker
          queryKey={['admin', 'purchase-orders', 'product-options']}
          search={purchasingApi.productOptions}
          describe={(product) => `${product.sku} · cost ${formatMoney(product.costPrice)}`}
          taken={lines.map((line) => line.productId)}
          takenLabel="Already on the order"
          onPick={add}
          error={error('lines')}
          inputRef={search}
        />
        {lines.length === 0 && <p className="muted">No lines yet.</p>}
        {lines.map((line) => {
          const lineError = errors.lines[line.productId] ?? {}
          return (
            <fieldset key={line.productId} id={`line-${line.productId}`} tabIndex={-1} className="order-line">
              <legend>
                {line.name} ({line.sku})
              </legend>
              {lineError.productId && <p className="field-error">{lineError.productId}</p>}
              <div className="order-line__fields">
                <Field id={`quantity-${line.productId}`} label="Quantity" error={lineError.quantity}>
                  <input
                    id={`quantity-${line.productId}`}
                    type="number"
                    inputMode="numeric"
                    min={1}
                    step={1}
                    value={line.quantity}
                    onChange={(event) => change(line.productId, { quantity: event.target.value })}
                  />
                </Field>
                <Field id={`cost-${line.productId}`} label="Unit cost" error={lineError.unitCost}>
                  <input
                    id={`cost-${line.productId}`}
                    type="number"
                    inputMode="decimal"
                    min={0}
                    step="0.01"
                    value={line.unitCost}
                    onChange={(event) => change(line.productId, { unitCost: event.target.value })}
                  />
                </Field>
              </div>
              <div className="row row--between">
                <span>Line total {formatMoney(lineTotal(line))}</span>
                <button
                  type="button"
                  className="btn btn-danger"
                  aria-label={`Remove ${line.name}`}
                  onClick={() => remove(line.productId)}
                >
                  Remove
                </button>
              </div>
            </fieldset>
          )
        })}
        <p className="price order-total">Order total {formatMoney(total)}</p>
      </div>

      <div className="row row--actions">
        <Link to={order ? `/admin/purchasing/orders/${order.id}` : '/admin/purchasing'} className="btn">
          Cancel
        </Link>
        <button type="submit" className="btn btn-primary" disabled={save.isPending || !suppliers.data}>
          Save order
        </button>
      </div>
    </form>
  )
}
