import { api } from '@/shared/api/client'
import type { CreateSettingInput, CreateUserInput, DashboardSummary, Inquiry, InquiryStatus, RoleUpdate, RolesMatrix, SettingUpdate, SystemSetting, UserSummary } from './types'
import type { Paged } from '@/shared/api/types'

export type InquiryFilters = { status?: InquiryStatus; page?: number }

export const adminApi = {
  dashboard: () => api<DashboardSummary>('/admin/dashboard/summary'),

  inquiries: (filters: InquiryFilters) => api<Paged<Inquiry>>('/admin/inquiries', { query: filters }),
  updateInquiryStatus: (id: string, status: InquiryStatus) =>
    api<Inquiry>(`/admin/inquiries/${id}/status`, { method: 'PUT', body: { status } }),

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
