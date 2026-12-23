import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { BatchesTable } from './BatchesTable'
import { productsApi } from './api'
import { ApiError } from '@/shared/api/client'
import type { AdminProduct, StockMovementInput, StockReason } from './types'
import { Field, firstError } from '@/shared/components/Field'
import { formatDateTime, formatExpiryDate, todayInManila } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

/** sign: +1 adds stock, -1 removes it, 0 means the user chooses (adjustments). */
const reasons: { value: StockReason; sign: 1 | -1 | 0 }[] = [
  { value: 'Received', sign: 1 },
  { value: 'Returned', sign: 1 },
  { value: 'Sold', sign: -1 },
  { value: 'Damaged', sign: -1 },
  { value: 'Expired', sign: -1 },
  { value: 'Adjustment', sign: 0 },
]

/** Error keys the panel renders next to a field; any other server error becomes a form-level alert. */
const fieldKeys = ['quantityChange', 'reason', 'note', 'lotNumber', 'expiryDate', 'batchId']

const MAX_QUANTITY = 2147483647

export function StockPanel({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState<StockReason>('Received')
  const [direction, setDirection] = useState<'increase' | 'decrease'>('increase')
  const [quantity, setQuantity] = useState('')
  const [note, setNote] = useState('')
  const [lotNumber, setLotNumber] = useState('')
  const [expiryDate, setExpiryDate] = useState('')
  const [batchId, setBatchId] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({})

  const history = useQuery({
    queryKey: ['admin', 'stock', product.id],
    queryFn: () => productsApi.stockMovements(product.id),
  })

  // Same key as the batches table, so the two share one cached request.
  const batches = useQuery({
    queryKey: ['admin', 'batches', product.id],
    queryFn: () => productsApi.batches(product.id),
    enabled: product.tracksExpiry,
  })

  const record = useMutation({
    mutationFn: (input: StockMovementInput) => productsApi.recordStock(product.id, input),
    onSuccess: async () => {
      setQuantity('')
      setNote('')
      setLotNumber('')
      setExpiryDate('')
      setBatchId('')
      setErrors({})
      notify.success('Stock movement recorded.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400) {
        const rendered = fieldKeys.filter((key) => error.errors[key]?.length)
        if (rendered.length > 0) {
          setErrors(error.errors)
          return
        }
        const detail = Object.values(error.errors).flat()[0] ?? error.message
        setErrors({ form: [detail || 'Could not record the movement.'] })
        return
      }
      setErrors({ form: ['Could not record the movement.'] })
    },
  })

  const fixedSign = reasons.find((r) => r.value === reason)!.sign
  const sign = fixedSign !== 0 ? fixedSign : direction === 'increase' ? 1 : -1
  const low = product.stockOnHand <= product.reorderLevel
  const receivingByLot = product.tracksExpiry && reason === 'Received'
  const pickingBatch = product.tracksExpiry && reason !== 'Received'

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const amount = Number(quantity)
    if (!Number.isSafeInteger(amount) || amount < 1 || amount > MAX_QUANTITY) {
      setErrors({ quantityChange: [`Enter a whole number between 1 and ${MAX_QUANTITY}.`] })
      return
    }
    setErrors({})
    const input: StockMovementInput = { quantityChange: sign * amount, reason, note: note.trim() || null }
    if (product.tracksExpiry) {
      if (reason === 'Received') {
        input.lotNumber = lotNumber.trim() || null
        input.expiryDate = expiryDate || null
      } else {
        input.batchId = batchId || null
      }
    }
    record.mutate(input)
  }

  return (
    <section className="card stack" aria-labelledby="stock-heading">
      <h2 id="stock-heading">Stock</h2>
      <p className="row">
        <span>
          On hand: <strong>{product.stockOnHand}</strong>
        </span>
        {product.onOrder > 0 && (
          <span>
            On order: <strong>{product.onOrder}</strong>
          </span>
        )}
        {low && <span className="badge badge--bad">Low stock</span>}
      </p>

      {product.tracksExpiry && <BatchesTable product={product} />}

      <form className="stack" onSubmit={onSubmit} noValidate>
        {firstError(errors, 'form') && (
          <div role="alert" className="alert alert--error">
            {firstError(errors, 'form')}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="stock-reason" label="Reason" error={firstError(errors, 'reason')}>
            <select
              id="stock-reason"
              value={reason}
              onChange={(e) => {
                setReason(e.target.value as StockReason)
                setBatchId('') // the lots on offer depend on the reason
              }}
            >
              {reasons.map((r) => (
                <option key={r.value} value={r.value}>
                  {r.value}
                </option>
              ))}
            </select>
          </Field>
          {fixedSign === 0 && (
            <Field id="stock-direction" label="Direction">
              <select
                id="stock-direction"
                value={direction}
                onChange={(e) => {
                  setDirection(e.target.value as 'increase' | 'decrease')
                  setBatchId('')
                }}
              >
                <option value="increase">Increase</option>
                <option value="decrease">Decrease</option>
              </select>
            </Field>
          )}
          {receivingByLot && (
            <>
              <Field id="stock-lot" label="Lot number" error={firstError(errors, 'lotNumber')}>
                <input id="stock-lot" value={lotNumber} onChange={(e) => setLotNumber(e.target.value)} />
              </Field>
              <Field id="stock-expiry" label="Expiry date" error={firstError(errors, 'expiryDate')}>
                <input
                  id="stock-expiry"
                  type="date"
                  min={todayInManila()}
                  value={expiryDate}
                  onChange={(e) => setExpiryDate(e.target.value)}
                />
              </Field>
            </>
          )}
          {pickingBatch && (
            <Field id="stock-batch" label="Batch" error={firstError(errors, 'batchId')}>
              <select id="stock-batch" value={batchId} onChange={(e) => setBatchId(e.target.value)}>
                <option value="">Choose a batch</option>
                {(batches.data ?? [])
                  // An empty lot can still take stock back (a return, an increase), but nothing can leave it.
                  .filter((b) => b.quantity > 0 || sign > 0)
                  .map((b) => (
                    <option key={b.id} value={b.id}>
                      {`${b.lotNumber} · ${b.expiryDate ? formatExpiryDate(b.expiryDate) : 'no expiry'} · ${b.quantity} on hand${b.status === 'Expired' ? ' (expired)' : ''}`}
                    </option>
                  ))}
              </select>
            </Field>
          )}
          <Field id="stock-quantity" label="Quantity" error={firstError(errors, 'quantityChange')}>
            <input
              id="stock-quantity"
              type="number"
              min="1"
              step="1"
              inputMode="numeric"
              value={quantity}
              onChange={(e) => setQuantity(e.target.value)}
            />
          </Field>
          <Field id="stock-note" label="Note" error={firstError(errors, 'note')}>
            <input id="stock-note" value={note} onChange={(e) => setNote(e.target.value)} />
          </Field>
        </div>
        <button type="submit" className="btn btn-primary" disabled={record.isPending}>
          Record movement
        </button>
      </form>

      {history.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the stock history.
        </div>
      )}
      {history.data && history.data.length === 0 && <p className="muted">No stock movements yet.</p>}
      {history.data && history.data.length > 0 && (
        <ul className="stack" aria-label="Stock history">
          {history.data.map((m) => (
            <li key={m.id} className="row row--between">
              <span>
                <strong>{m.quantityChange > 0 ? `+${m.quantityChange}` : m.quantityChange}</strong> {m.reason}
                {m.lotNumber ? ` — lot ${m.lotNumber}` : ''}
                {m.note ? ` — ${m.note}` : ''}
              </span>
              <span className="muted">
                {m.createdBy} · {formatDateTime(m.createdAt)}
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
