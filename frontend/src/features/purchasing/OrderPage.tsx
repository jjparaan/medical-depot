import { Link } from 'react-router-dom'

/** Placeholder: the order's details, actions and receiving are built next. */
export function OrderPage() {
  return (
    <div className="stack">
      <h1>Purchase order</h1>
      <p>Order details are not available yet.</p>
      <Link to="/admin/purchasing" className="tap-link">
        Back to orders
      </Link>
    </div>
  )
}
