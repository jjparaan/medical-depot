import { api } from '@/shared/api/client'
import type { CreateSettingInput, CreateUserInput, RoleUpdate, RolesMatrix, SettingUpdate, SystemSetting, UserSummary } from './types'

export const adminApi = {
  users: () => api<UserSummary[]>('/admin/users'),
  createUser: (input: CreateUserInput) => api<UserSummary>('/admin/users', { method: 'POST', body: input }),

  // The four roles are fixed: the matrix can be read and saved, never created into or deleted from.
  roles: () => api<RolesMatrix>('/admin/roles'),
  updateRoles: (roles: RoleUpdate[]) => api<RolesMatrix>('/admin/roles', { method: 'PUT', body: { roles } }),

  // No delete: settings can be added and edited, never removed.
  settings: () => api<SystemSetting[]>('/admin/settings'),
  createSetting: (input: CreateSettingInput) => api<SystemSetting>('/admin/settings', { method: 'POST', body: input }),
  updateSettings: (items: SettingUpdate[]) => api<SystemSetting[]>('/admin/settings', { method: 'PUT', body: { items } }),
}
