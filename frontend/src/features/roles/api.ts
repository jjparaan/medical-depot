import { api } from '@/shared/api/client'
import type { RoleUpdate, RolesMatrix } from './types'

export const rolesApi = {
  // The four roles are fixed: the matrix can be read and saved, never created into or deleted from.
  roles: () => api<RolesMatrix>('/admin/roles'),
  updateRoles: (roles: RoleUpdate[]) => api<RolesMatrix>('/admin/roles', { method: 'PUT', body: { roles } }),
}
