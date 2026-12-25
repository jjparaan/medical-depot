import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { purchasingApi } from './api'
import { EditDetailsModal } from './EditDetailsModal'
import { ReceiveModal } from './ReceiveModal'
import { statusBadge } from './status'
import type { Order, OrderAction, OrderLine } from './types'
import { ApiError } from '@/shared/api/client'
import { Modal } from '@/shared/components/Modal'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatDateTime, formatExpiryDate, formatMoney } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

type LineSortKey = 'product' | 'ordered' | 'received' | 'outstanding' | 'unitCost' | 'lineTotal'

const lineColumns: SortColumn<LineSortKey>[] = [
  { key: 'product', label: 'Product' },
  { key: 'ordered', label: 'Ordered' },
  { key: 'received', label: 'Received' },
  { key: 'outstanding', label: 'Outstanding' },
  { key: 'unitCost', label: 'Unit cost' },
  { key: 'lineTotal', label: 'Line total' },
]
const lineSortValues: Record<LineSortKey, (line: OrderLine) => string | number> = {
  product: (line) => line.productName,
  ordered: (line) => line.quantity,
  received: (line) => line.receivedQuantity,
  outstanding: (line) => line.quantity - line.receivedQuantity,
  unitCost: (line) => line.unitCost,
  lineTotal: (line) => line.quantity * line.unitCost,
}

const fallbackMessage = 'Could not update the order.'

const actionToasts: Record<OrderAction, string> = {
  order: 'Order marked as ordered.',
  cancel: 'Order cancelled.',
  close: 'Order closed short.',
}

type Dialog = 'receive' | 'details' | 'cancel' | 'close' | null

export function OrderPage() {
  const { id = '' } = useParams()
  return <OrderView key={id} id={id} />
}

function OrderView({ id }: { id: string }) {
  const order = useQuery({ queryKey: ['admin', 'purchase-order', id], queryFn: () => purchasingApi.order(id) })

  const reveal = useReveal(!order.data && !order.isError)
  if (!order.data) {
    if (order.isError) {
      const missing = order.error instanceof ApiError && order.error.status === 404
      return (
        <div className="stack">
          <div role="alert" className="alert alert--error">
            {missing ? 'This order does not exist.' : 'Could not load the order. Please try again.'}
          </div>
          <Link to="/admin/purchasing" className="tap-link">
            Back to orders
          </Link>
        </div>
      )
    }
    return <Loading label="Loading order…" shape="form" />
  }
  return (
    <div className={reveal}>
      <OrderDetails order={order.data} />
    </div>
  )
}

function OrderDetails({ order }: { order: Order }) {
  const queryClient = useQueryClient()
  const [dialog, setDialog] = useState<Dialog>(null)
  // Null until a column is chosen: the lines are then as they were entered.
  const [lineSort, setLineSort] = useState<Sort<LineSortKey> | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  // Where focus goes when a dialog closes: the button that opened it, or the heading once the order has changed.
  const returnFocusTo = useRef<HTMLElement | null>(null)

  function show(changed: Order) {
    queryClient.setQueryData(['admin', 'purchase-order', changed.id], changed)
    void queryClient.invalidateQueries({ queryKey: ['admin'] })
    // The button that was used may be gone with the old status.
    returnFocusTo.current = heading.current
    setDialog(null)
  }

  const act = useMutation({
    mutationFn: (action: OrderAction) => purchasingApi.changeStatus(order.id, action),
    onSuccess: (changed, action) => {
      notify.success(actionToasts[action])
      show(changed)
      if (action === 'order') heading.current?.focus()
    },
    onError: (error) => {
      // A conflict says why in its own sentence, and means what is shown is out of date.
      if (error instanceof ApiError && error.status === 409) {
        setActionError(error.message)
        setDialog(null)
        void queryClient.invalidateQueries({ queryKey: ['admin'] })
        return
      }
      setActionError(fallbackMessage)
    },
  })

  function run(action: OrderAction) {
    setActionError(null)
    act.mutate(action)
  }

  function open(next: Dialog, opener: HTMLElement) {
    setActionError(null)
    returnFocusTo.current = opener
    setDialog(next)
  }

  const { status } = order
  const badge = statusBadge(status, order.closedShort)
  const placed = status === 'Ordered' || status === 'PartlyReceived'
  const finished = status === 'Received' || status === 'Cancelled'
  const confirming = dialog === 'cancel' || dialog === 'close' ? dialog : null
  const unreceived = order.lines.reduce((sum, line) => sum + line.quantity - line.receivedQuantity, 0)

  return (
    <div className="stack">
      <Link to="/admin/purchasing" className="tap-link">
        Back to orders
      </Link>
      <div className="row row--between">
        <h1 ref={heading} tabIndex={-1}>
          {order.number}
        </h1>
        {!finished && (
          <div className="row">
            {status === 'Draft' && (
              <>
                <Link to={`/admin/purchasing/orders/${order.id}/edit`} className="btn">
                  Edit
                </Link>
                <button type="button" className="btn btn-primary" disabled={act.isPending} onClick={() => run('order')}>
                  Mark as ordered
                </button>
              </>
            )}
            {placed && (
              <>
                <button type="button" className="btn btn-primary" onClick={(event) => open('receive', event.currentTarget)}>
                  Receive
                </button>
                <button type="button" className="btn" onClick={(event) => open('details', event.currentTarget)}>
                  Edit details
                </button>
              </>
            )}
            {(status === 'Draft' || status === 'Ordered') && (
              <button type="button" className="btn btn-danger" onClick={(event) => open('cancel', event.currentTarget)}>
                Cancel order
              </button>
            )}
            {status === 'PartlyReceived' && (
              <button type="button" className="btn btn-danger" onClick={(event) => open('close', event.currentTarget)}>
                Close short
              </button>
            )}
          </div>
        )}
      </div>
      {actionError && !confirming && (
        <div role="alert" className="alert alert--error">
          {actionError}
        </div>
      )}

      <section className="card" aria-label="Order summary">
        <dl className="order-summary">
          <div>
            <dt>Supplier</dt>
            <dd>{order.supplierName}</dd>
          </div>
          <div>
            <dt>Status</dt>
            <dd>
              <span className={badge.className}>{badge.label}</span>
            </dd>
          </div>
          <div>
            <dt>Expected date</dt>
            <dd>{order.expectedOn ? formatExpiryDate(order.expectedOn) : 'Not set'}</dd>
          </div>
          <div>
            <dt>Total</dt>
            <dd className="price">{formatMoney(order.total)}</dd>
          </div>
          <div className="order-summary__notes">
            <dt>Notes</dt>
            <dd>{order.notes ?? 'None'}</dd>
          </div>
        </dl>
      </section>

      <h2>Products</h2>
      <SortSelect id="order-lines-sort" columns={lineColumns} sort={lineSort} onSort={setLineSort} phoneOnly />
      <table className="users-table order-lines" aria-label="Order lines">
        <thead>
          <tr>
            {lineColumns.map((column) => (
              <SortableHeader key={column.key} column={column} sort={lineSort} onSort={setLineSort} />
            ))}
          </tr>
        </thead>
        <tbody>
          {sortRows(order.lines, lineSort, lineSortValues).map((line) => (
            <tr key={line.id}>
              <th scope="row">
                {line.productName} <span className="muted">({line.sku})</span>
              </th>
              <td data-label="Ordered">{line.quantity}</td>
              <td data-label="Received">{line.receivedQuantity}</td>
              {/* Nothing more is expected once an order is received or cancelled. */}
              <td data-label="Outstanding">{finished ? 0 : line.quantity - line.receivedQuantity}</td>
              <td data-label="Unit cost">{formatMoney(line.unitCost)}</td>
              <td data-label="Line total">{formatMoney(line.quantity * line.unitCost)}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <section className="card stack" aria-labelledby="history-heading">
        <h2 id="history-heading">Receiving history</h2>
        {order.receipts.length === 0 && <p className="muted">Nothing received yet.</p>}
        {order.receipts.length > 0 && (
          <ul className="stack" aria-labelledby="history-heading">
            {order.receipts.map((receipt) => (
              <li key={receipt.id} className="row row--between">
                <span>
                  <strong>+{receipt.quantity}</strong> {receipt.productName}
                  {receipt.lotNumber ? ` — lot ${receipt.lotNumber}` : ''}
                </span>
                <span className="muted">
                  {receipt.createdBy} · {formatDateTime(receipt.createdAt)}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>

      {dialog === 'receive' && (
        <ReceiveModal order={order} returnFocusTo={returnFocusTo} onClose={() => setDialog(null)} onReceived={show} />
      )}
      {dialog === 'details' && (
        <EditDetailsModal order={order} returnFocusTo={returnFocusTo} onClose={() => setDialog(null)} onSaved={show} />
      )}
      {confirming && (
        <Modal labelledBy="confirm-heading" returnFocusTo={returnFocusTo} onClose={() => !act.isPending && setDialog(null)}>
          <div className="stack">
            <h2 id="confirm-heading">
              {confirming === 'cancel' ? `Cancel ${order.number}?` : `Close ${order.number} short?`}
            </h2>
            <p>
              {confirming === 'cancel'
                ? 'The order is kept in the list as cancelled. This cannot be undone.'
                : `${unreceived} ${unreceived === 1 ? 'unit has' : 'units have'} not arrived and will no longer be expected. This cannot be undone.`}
            </p>
            {actionError && (
              <div role="alert" className="alert alert--error">
                {actionError}
              </div>
            )}
            <div className="row row--actions">
              <button type="button" className="btn" disabled={act.isPending} onClick={() => setDialog(null)}>
                {confirming === 'cancel' ? 'Keep order' : 'Keep open'}
              </button>
              <button type="button" className="btn btn-danger" disabled={act.isPending} onClick={() => run(confirming)}>
                {confirming === 'cancel' ? 'Cancel order' : 'Close short'}
              </button>
            </div>
          </div>
        </Modal>
      )}
    </div>
  )
}
