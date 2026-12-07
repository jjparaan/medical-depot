import { api } from '@/shared/api/client'
import type { AdminProduct, Category, CreateSettingInput, CreateUserInput, DashboardSummary, Inquiry, InquiryStatus, ProductInput, RoleUpdate, RolesMatrix, SettingUpdate, StockMovement, StockMovementInput, SystemSetting, UserSummary } from './types'
import type { Paged } from '@/shared/api/types'

export type AdminProductFilters = {
  search?: string
  categoryId?: string
  lowStockOnly?: boolean
  page?: number
}

export type InquiryFilters = { status?: InquiryStatus; page?: number }

export const adminApi = {
  dashboard: () => api<DashboardSummary>('/admin/dashboard/summary'),

  categories: () => api<Category[]>('/admin/categories'),
  createCategory: (name: string) => api<Category>('/admin/categories', { method: 'POST', body: { name } }),

  products: (filters: AdminProductFilters) => api<Paged<AdminProduct>>('/admin/products', { query: filters }),
  product: (id: string) => api<AdminProduct>(`/admin/products/${id}`),
  createProduct: (input: ProductInput) => api<AdminProduct>('/admin/products', { method: 'POST', body: input }),
  updateProduct: (id: string, input: ProductInput) =>
    api<AdminProduct>(`/admin/products/${id}`, { method: 'PUT', body: input }),

  stockMovements: (productId: string) => api<StockMovement[]>(`/admin/products/${productId}/stock-movements`),
  recordStock: (productId: string, input: StockMovementInput) =>
    api<StockMovement>(`/admin/products/${productId}/stock-movements`, { method: 'POST', body: input }),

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
