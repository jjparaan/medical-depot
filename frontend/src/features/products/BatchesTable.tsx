import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { productsApi } from './api'
import { ApiError } from '@/shared/api/client'
import type { AdminProduct, Batch, BatchStatus } from './types'
import { ToggleField, Field, firstError } from '@/shared/components/Field'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatExpiryDate } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'

type SortKey = 'lot' | 'expires' | 'onHand'

const columns: SortColumn<SortKey>[] = [
  { key: 'lot', label: 'Lot' },
  { key: 'expires', label: 'Expires' },
  { key: 'onHand', label: 'On hand' },
]
const sortValues: Record<SortKey, (batch: Batch) => string | number | null> = {
  lot: (batch) => batch.lotNumber,
  expires: (batch) => batch.expiryDate,
  onHand: (batch) => batch.quantity,
}

const statusBadge: Partial<Record<BatchStatus, { label: string; className: string }>> = {
  Expired: { label: 'Expired', className: 'badge badge--bad' },
  ExpiringSoon: { label: 'Expiring soon', className: 'badge badge--warn' },
}

/** Error keys rendered next to the edit fields; any other server error becomes an alert above the table. */
const fieldKeys = ['lotNumber', 'expiryDate']

/** The lots of a product that tracks expiry, soonest expiry first unless a column is chosen, with inline editing of the lot number and date. */
export function BatchesTable({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const [sort, setSort] = useState<Sort<SortKey>>({ by: 'expires', dir: 'asc' })
  const [showEmpty, setShowEmpty] = useState(false)
  const [editing, setEditing] = useState<string | null>(null)
  const [lotNumber, setLotNumber] = useState('')
  const [expiryDate, setExpiryDate] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({})

  const batches = useQuery({
    queryKey: ['admin', 'batches', product.id],
    queryFn: () => productsApi.batches(product.id),
  })

  const save = useMutation({
    mutationFn: ({ id, ...input }: { id: string; lotNumber: string; expiryDate: string | null }) =>
      productsApi.updateBatch(product.id, id, input),
    onSuccess: async () => {
      setEditing(null)
      setErrors({})
      notify.success('Batch saved.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400) {
        if (fieldKeys.some((key) => error.errors[key]?.length)) {
          setErrors(error.errors)
          return
        }
        const detail = Object.values(error.errors).flat()[0] ?? error.message
        setErrors({ form: [detail || 'Could not save the batch.'] })
        return
      }
      setErrors({ form: ['Could not save the batch.'] })
    },
  })

  function startEditing(batch: Batch) {
    setEditing(batch.id)
    setLotNumber(batch.lotNumber)
    setExpiryDate(batch.expiryDate ?? '')
    setErrors({})
  }

  function cancelEditing() {
    setEditing(null)
    setErrors({})
  }

  const all = sortRows(batches.data ?? [], sort, sortValues)
  const shown = showEmpty ? all : all.filter((b) => b.quantity > 0)
  const hasEmpty = all.some((b) => b.quantity <= 0)

  return (
    <div className="stack">
      {batches.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the batches.
        </div>
      )}
      {firstError(errors, 'form') && (
        <div role="alert" className="alert alert--error">
          {firstError(errors, 'form')}
        </div>
      )}
      {batches.data && hasEmpty && (
        <ToggleField id="batches-show-empty" label="Show empty batches" checked={showEmpty} onChange={setShowEmpty} />
      )}
      {batches.data && shown.length === 0 && <p className="muted">No batches with stock.</p>}
      {shown.length > 0 && (
        <>
          <SortSelect id="batches-sort" columns={columns} sort={sort} onSort={setSort} phoneOnly />
          <table className="batches-table">
            <caption>Batches</caption>
            <thead>
              <tr>
                {columns.map((column) => (
                  <SortableHeader key={column.key} column={column} sort={sort} onSort={setSort} />
                ))}
                <th scope="col">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {shown.map((batch) => {
                const badge = statusBadge[batch.status]
                if (editing === batch.id) {
                  return (
                    <tr key={batch.id}>
                      <th scope="row">
                        <Field id={`batch-lot-${batch.id}`} label="Lot number" error={firstError(errors, 'lotNumber')}>
                          <input
                            id={`batch-lot-${batch.id}`}
                            value={lotNumber}
                            onChange={(e) => setLotNumber(e.target.value)}
                          />
                        </Field>
                      </th>
                      <td>
                        <Field id={`batch-expiry-${batch.id}`} label="Expiry date" error={firstError(errors, 'expiryDate')}>
                          <input
                            id={`batch-expiry-${batch.id}`}
                            type="date"
                            value={expiryDate}
                            onChange={(e) => setExpiryDate(e.target.value)}
                          />
                        </Field>
                      </td>
                      <td data-label="On hand">{batch.quantity}</td>
                      <td className="batches-cell--actions">
                        <div className="row">
                          <button
                            type="button"
                            className="btn btn-primary"
                            aria-label={`Save lot ${batch.lotNumber}`}
                            disabled={save.isPending}
                            onClick={() => {
                              setErrors({})
                              save.mutate({ id: batch.id, lotNumber: lotNumber.trim(), expiryDate: expiryDate || null })
                            }}
                          >
                            Save
                          </button>
                          <button
                            type="button"
                            className="btn"
                            aria-label={`Cancel editing lot ${batch.lotNumber}`}
                            onClick={cancelEditing}
                          >
                            Cancel
                          </button>
                        </div>
                      </td>
                    </tr>
                  )
                }
                return (
                  <tr key={batch.id}>
                    <th scope="row" data-label="Lot">
                      {batch.lotNumber}
                    </th>
                    <td data-label="Expires">
                      <span className="row">
                        <span>{batch.expiryDate ? formatExpiryDate(batch.expiryDate) : <span className="muted">No expiry date</span>}</span>
                        {badge && <span className={badge.className}>{badge.label}</span>}
                      </span>
                    </td>
                    <td data-label="On hand">{batch.quantity}</td>
                    <td className="batches-cell--actions">
                      <button
                        type="button"
                        className="btn"
                        aria-label={`Edit lot ${batch.lotNumber}`}
                        disabled={save.isPending}
                        onClick={() => startEditing(batch)}
                      >
                        Edit
                      </button>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </>
      )}
    </div>
  )
}
