import { Navigate } from 'react-router-dom'
import { defaultAdminPath } from '../../auth/access'
import { useAuth } from '../../auth/AuthContext'

/** `/admin` has no page of its own: send each user to the first module they may open. */
export function AdminHome() {
  const { user } = useAuth()
  return <Navigate to={defaultAdminPath(user?.permissions ?? [])} replace />
}
