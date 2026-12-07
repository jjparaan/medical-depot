import { Link } from 'react-router-dom'

export function ForbiddenPage() {
  return (
    <div className="stack">
      <h1>Access denied</h1>
      <p>You don't have access to this page.</p>
      <Link to="/admin" className="btn btn-primary">
        Back to admin home
      </Link>
    </div>
  )
}
