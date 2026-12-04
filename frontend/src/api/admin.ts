import { api } from './client'
import type { AdminProduct, Category, Paged, ProductInput } from './types'

export type AdminProductFilters = {
  search?: string
  categoryId?: string
  lowStockOnly?: boolean
  page?: number
}

export const adminApi = {
  categories: () => api<Category[]>('/admin/categories'),
  createCategory: (name: string) => api<Category>('/admin/categories', { method: 'POST', body: { name } }),

  products: (filters: AdminProductFilters) => api<Paged<AdminProduct>>('/admin/products', { query: filters }),
  product: (id: string) => api<AdminProduct>(`/admin/products/${id}`),
  createProduct: (input: ProductInput) => api<AdminProduct>('/admin/products', { method: 'POST', body: input }),
  updateProduct: (id: string, input: ProductInput) =>
    api<AdminProduct>(`/admin/products/${id}`, { method: 'PUT', body: input }),
}
