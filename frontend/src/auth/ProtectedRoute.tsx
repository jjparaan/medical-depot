import { Navigate, Outlet, useLocation } from 'react-router-dom'
import type { PermissionKey } from '../api/types'
import { ForbiddenPage } from '../pages/ForbiddenPage'
import { useAuth } from './AuthContext'

/** Layout route: lets signed-in users (optionally those holding a permission) through to its child routes. */
export function ProtectedRoute({ permission }: { permission?: PermissionKey }) {
  const { user, loading, can } = useAuth()
  const location = useLocation()

  if (loading) return <p role="status" className="container page">Loading…</p>
  if (!user) return <Navigate to="/admin/login" replace state={{ from: location.pathname }} />
  if (permission && !can(permission)) return <ForbiddenPage />
  return <Outlet />
}
