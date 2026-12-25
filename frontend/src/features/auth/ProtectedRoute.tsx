import type { ReactNode } from 'react'
import { Navigate, Outlet, useLocation } from 'react-router-dom'
import type { PermissionKey } from './types'
import { ForbiddenPage } from './ForbiddenPage'
import { useAuth } from './AuthContext'

interface ProtectedRouteProps {
  permission?: PermissionKey
  /** What to show while the sign-in is checked, after a refresh. Only the outermost route needs it. */
  loading?: ReactNode
}

/** Layout route: lets signed-in users (optionally those holding a permission) through to its child routes. */
export function ProtectedRoute({ permission, loading: placeholder = null }: ProtectedRouteProps) {
  const { user, loading, can } = useAuth()
  const location = useLocation()

  if (loading) return placeholder
  if (!user) return <Navigate to="/admin/login" replace state={{ from: location.pathname }} />
  if (permission && !can(permission)) return <ForbiddenPage />
  return <Outlet />
}
