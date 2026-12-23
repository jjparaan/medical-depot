import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { purchasingApi } from './api'
import { PurchasingTabs } from './PurchasingTabs'
import { statusBadge, statusLabels } from './status'
import type { PurchaseOrderStatus } from './types'
import { FilterBar, TextFilter } from '@/shared/components/FilterBar'
import { Pagination } from '@/shared/components/Pagination'
import { formatExpiryDate, formatMoney } from '@/shared/lib/format'
import { useDebouncedSearch } from '@/shared/lib/useDebouncedSearch'

const filters: { label: string; value: PurchaseOrderStatus | '' }[] = [
  { label: 'All', value: '' },
  ...(Object.keys(statusLabels) as PurchaseOrderStatus[]).map((value) => ({ label: statusLabels[value], value })),
]

export function OrdersPage() {
  const [status, setStatus] = useState<PurchaseOrderStatus | ''>('')
  const [page, setPage] = useState(1)
  const { input, setInput, term } = useDebouncedSearch(() => setPage(1))

  const orders = useQuery({
    queryKey: ['admin', 'purchase-orders', status, term, page],
    queryFn: () => purchasingApi.orders({ status: status || undefined, search: term, page }),
    placeholderData: keepPreviousData,
  })

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Purchasing</h1>
        <Link to="/admin/purchasing/orders/new" className="btn btn-primary">
          New order
        </Link>
      </div>
      <PurchasingTabs />

      <FilterBar label="Filter orders">
        <div className="chips" role="group" aria-label="Filter by status">
          {filters.map((filter) => (
            <button
              key={filter.label}
              type="button"
              className="chip"
              aria-pressed={status === filter.value}
              onClick={() => {
                setStatus(filter.value)
                setPage(1)
              }}
            >
              {filter.label}
            </button>
          ))}
        </div>
        <TextFilter id="order-search" label="Search orders" placeholder="Supplier or order number" value={input} onChange={setInput} />
      </FilterBar>

      {orders.isPending && <p role="status">Loading orders…</p>}
      {orders.isError && (
        <div role="alert" className="alert alert--error">
          Could not load purchase orders. Please try again.
        </div>
      )}
      {orders.data && orders.data.items.length === 0 && <p>No purchase orders found.</p>}
      {orders.data && orders.data.items.length > 0 && (
        <>
          <ul className="list-grid" aria-label="Purchase orders">
            {orders.data.items.map((order) => {
              const badge = statusBadge(order.status, order.closedShort)
              return (
                <li key={order.id} className="card stack">
                  <div className="row row--between">
                    <Link to={`/admin/purchasing/orders/${order.id}`} className="tap-link">
                      <strong>{order.number}</strong>
                    </Link>
                    <span className="price">{formatMoney(order.total)}</span>
                  </div>
                  <span className="muted order-card__supplier">{order.supplierName}</span>
                  <span className="row">
                    <span className={badge.className}>{badge.label}</span>
                    {order.expectedOn && <span className="muted">Expected {formatExpiryDate(order.expectedOn)}</span>}
                  </span>
                </li>
              )
            })}
          </ul>
          <Pagination page={page} pageSize={orders.data.pageSize} total={orders.data.total} onChange={setPage} />
        </>
      )}
    </div>
  )
}
