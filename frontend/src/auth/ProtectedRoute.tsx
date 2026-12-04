import { Navigate, Outlet, useLocation } from 'react-router-dom'
import type { Role } from '../api/types'
import { ForbiddenPage } from '../pages/ForbiddenPage'
import { useAuth } from './AuthContext'

/** Layout route: lets signed-in users (optionally restricted to certain roles) through to its child routes. */
export function ProtectedRoute({ roles }: { roles?: Role[] }) {
  const { user, loading, hasRole } = useAuth()
  const location = useLocation()

  if (loading) return <p role="status" className="container page">Loading…</p>
  if (!user) return <Navigate to="/admin/login" replace state={{ from: location.pathname }} />
  if (roles && !hasRole(...roles)) return <ForbiddenPage />
  return <Outlet />
}
