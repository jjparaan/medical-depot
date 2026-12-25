import { useId, useRef, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import type { ExpiryListItem } from './types'
import { productsApi } from '@/features/products'
import { ApiError } from '@/shared/api/client'
import { Modal } from '@/shared/components/Modal'
import { formatExpiryDate } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`

function daysLeftText(daysLeft: number): string {
  if (daysLeft < 0) return `expired ${plural(-daysLeft, 'day')} ago`
  if (daysLeft === 0) return 'expires today'
  return `${plural(daysLeft, 'day')} left`
}

function writeOffMessage(error: unknown): string {
  if (error instanceof ApiError) return Object.values(error.errors).flat()[0] ?? (error.message || 'Could not write off this lot.')
  return 'Could not write off this lot.'
}

/** One flagged lot on the dashboard. An expired lot can be written off here, after a confirmation dialog. */
export function ExpiryRow({ item, canWriteOff }: { item: ExpiryListItem; canWriteOff: boolean }) {
  const queryClient = useQueryClient()
  const [confirming, setConfirming] = useState(false)
  const opener = useRef<HTMLButtonElement>(null)
  const titleId = useId()
  const expired = item.daysLeft < 0

  const writeOff = useMutation({
    mutationFn: () =>
      productsApi.recordStock(item.productId, {
        quantityChange: -item.quantity,
        reason: 'Expired',
        note: `Written off: expired lot ${item.lotNumber}`,
        batchId: item.batchId,
      }),
    onSuccess: async () => {
      setConfirming(false)
      notify.success(`Lot ${item.lotNumber} written off.`)
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
  })

  const close = () => {
    setConfirming(false)
    writeOff.reset()
  }

  return (
    <li className="card expiry-row">
      <div className="row row--between">
        <span className="expiry-row__what">
          {canWriteOff ? (
            <Link to={`/admin/products/${item.productId}`} className="tap-link">
              {item.productName}
            </Link>
          ) : (
            item.productName
          )}{' '}
          <span className="muted">({item.sku})</span>
          <span className="muted expiry-row__lot">
            Lot {item.lotNumber} · {formatExpiryDate(item.expiryDate)} · {item.quantity} units
          </span>
        </span>
        <span className="expiry-row__status">
          <span className={`badge ${expired ? 'badge--bad' : 'badge--warn'}`}>{expired ? 'Expired' : 'Expiring soon'}</span>
          <span className="muted">{daysLeftText(item.daysLeft)}</span>
        </span>
      </div>

      {expired && canWriteOff && (
        <div>
          <button ref={opener} type="button" className="btn btn-danger" onClick={() => setConfirming(true)} aria-label={`Write off lot ${item.lotNumber} of ${item.productName}`}>
            Write off
          </button>
        </div>
      )}

      {confirming && (
        <Modal labelledBy={titleId} returnFocusTo={opener} onClose={() => !writeOff.isPending && close()}>
          <div className="stack">
            <h2 id={titleId}>
              Write off lot {item.lotNumber} of {item.productName}?
            </h2>
            <p>This takes {plural(item.quantity, 'unit')} out of stock as expired. It cannot be undone from here.</p>
            {writeOff.isError && (
              <div role="alert" className="alert alert--error">
                {writeOffMessage(writeOff.error)}
              </div>
            )}
            <div className="row row--actions">
              <button type="button" className="btn" onClick={close} disabled={writeOff.isPending}>
                Cancel
              </button>
              <button type="button" className="btn btn-danger" onClick={() => writeOff.mutate()} disabled={writeOff.isPending}>
                Write off {plural(item.quantity, 'unit')}
              </button>
            </div>
          </div>
        </Modal>
      )}
    </li>
  )
}
