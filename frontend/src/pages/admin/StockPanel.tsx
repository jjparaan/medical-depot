import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { adminApi } from '../../api/admin'
import { ApiError } from '../../api/client'
import type { AdminProduct, StockMovementInput, StockReason } from '../../api/types'
import { Field, firstError } from '../../components/Field'
import { formatDateTime } from '../../lib/format'

/** sign: +1 adds stock, -1 removes it, 0 means the user chooses (adjustments). */
const reasons: { value: StockReason; sign: 1 | -1 | 0 }[] = [
  { value: 'Received', sign: 1 },
  { value: 'Returned', sign: 1 },
  { value: 'Sold', sign: -1 },
  { value: 'Damaged', sign: -1 },
  { value: 'Expired', sign: -1 },
  { value: 'Adjustment', sign: 0 },
]

export function StockPanel({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState<StockReason>('Received')
  const [direction, setDirection] = useState<'increase' | 'decrease'>('increase')
  const [quantity, setQuantity] = useState('')
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({})

  const history = useQuery({
    queryKey: ['admin', 'stock', product.id],
    queryFn: () => adminApi.stockMovements(product.id),
  })

  const record = useMutation({
    mutationFn: (input: StockMovementInput) => adminApi.recordStock(product.id, input),
    onSuccess: async () => {
      setQuantity('')
      setNote('')
      setErrors({})
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error) =>
      setErrors(
        error instanceof ApiError && error.status === 400
          ? error.errors
          : { form: ['Could not record the movement. Please try again.'] },
      ),
  })

  const fixedSign = reasons.find((r) => r.value === reason)!.sign
  const low = product.stockOnHand <= product.reorderLevel

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const amount = Number(quantity)
    if (!Number.isInteger(amount) || amount < 1) {
      setErrors({ quantityChange: ['Enter a whole number of 1 or more.'] })
      return
    }
    const sign = fixedSign !== 0 ? fixedSign : direction === 'increase' ? 1 : -1
    setErrors({})
    record.mutate({ quantityChange: sign * amount, reason, note: note.trim() || null })
  }

  return (
    <section className="card stack" aria-labelledby="stock-heading">
      <h2 id="stock-heading">Stock</h2>
      <p className="row">
        <span>
          On hand: <strong>{product.stockOnHand}</strong>
        </span>
        {low && <span className="badge badge--bad">Low stock</span>}
      </p>

      <form className="stack" onSubmit={onSubmit} noValidate>
        {firstError(errors, 'form') && (
          <div role="alert" className="alert alert--error">
            {firstError(errors, 'form')}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="stock-reason" label="Reason" error={firstError(errors, 'reason')}>
            <select id="stock-reason" value={reason} onChange={(e) => setReason(e.target.value as StockReason)}>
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
                onChange={(e) => setDirection(e.target.value as 'increase' | 'decrease')}
              >
                <option value="increase">Increase</option>
                <option value="decrease">Decrease</option>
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
