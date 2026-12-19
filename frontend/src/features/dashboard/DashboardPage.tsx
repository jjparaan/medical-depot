import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { dashboardApi } from './api'
import { ExpiryRow } from './ExpiryRow'
import { useAuth } from '@/features/auth'
import { SalesSummarySection } from '@/features/sales'
import { formatMoney } from '@/shared/lib/format'

function Stat({ label, value, hint, link }: { label: string; value: string; hint?: string; link?: { to: string; text: string } }) {
  return (
    <section aria-label={label} className="card">
      <div className="muted">{label}</div>
      <div className="stat-value">{value}</div>
      {hint && <div className="muted">{hint}</div>}
      {link && (
        <div className="muted">
          <Link to={link.to} className="tap-link">
            {link.text}
          </Link>
        </div>
      )}
    </section>
  )
}

const batchCount = (n: number) => `${n} ${n === 1 ? 'batch' : 'batches'}`

export function DashboardPage() {
  const { can } = useAuth()
  const summary = useQuery({ queryKey: ['admin', 'dashboard'], queryFn: dashboardApi.dashboard })

  if (summary.isPending) return <p role="status">Loading dashboard…</p>
  if (summary.isError) {
    return (
      <div role="alert" className="alert alert--error">
        Could not load the dashboard. Please try again.
      </div>
    )
  }

  const data = summary.data
  // Product links need the products module (an investor sees the dashboard but not the product pages).
  const canOpenProducts = can('products')
  // The follow-ups card links to the filtered inquiries list for someone who can open it, and only when something is due.
  const followUpLink = can('inquiries') && data.followUpsDue > 0 ? { to: '/admin/inquiries?followUp=due', text: 'View' } : undefined

  return (
    <div className="stack">
      <h1>Dashboard</h1>

      <div className="grid grid--stats">
        <Stat label="Products" value={String(data.totalProducts)} hint={`${data.publishedProducts} published`} />
        <Stat label="Units on hand" value={String(data.unitsOnHand)} />
        <Stat label="Inventory value (cost)" value={formatMoney(data.inventoryCostValue)} />
        <Stat label="Inventory value (retail)" value={formatMoney(data.inventoryRetailValue)} />
        <Stat label="Low stock" value={String(data.lowStockCount)} />
        <Stat label="Out of stock" value={String(data.outOfStockCount)} />
        <Stat label="Expired" value={batchCount(data.expiredBatches)} hint={`${data.expiredUnits} units`} />
        <Stat label="Expiring soon" value={batchCount(data.expiringSoonBatches)} hint={`${data.expiringSoonUnits} units`} />
        <Stat label="Open inquiries" value={String(data.openInquiries)} />
        <Stat label="Follow-ups due" value={String(data.followUpsDue)} link={followUpLink} />
      </div>

      <SalesSummarySection />

      <h2>Low stock items</h2>
      {data.lowStock.length === 0 ? (
        <p>Nothing needs restocking.</p>
      ) : (
        <ul className="list-grid" aria-label="Low stock items">
          {data.lowStock.map((item) => (
            <li key={item.productId} className="card row row--between">
              <span>
                {canOpenProducts ? <Link to={`/admin/products/${item.productId}`} className="tap-link">{item.name}</Link> : item.name}{' '}
                <span className="muted">({item.sku})</span>
              </span>
              <span className="badge badge--bad">
                {item.stockOnHand} on hand · reorder at {item.reorderLevel}
              </span>
            </li>
          ))}
        </ul>
      )}

      <h2>Expiring and expired stock</h2>
      {data.expiryList.length === 0 ? (
        <p>No stock is expiring soon.</p>
      ) : (
        <ul className="list-grid" aria-label="Expiring stock">
          {data.expiryList.map((item) => (
            <ExpiryRow key={item.batchId} item={item} canWriteOff={canOpenProducts} />
          ))}
        </ul>
      )}
    </div>
  )
}
