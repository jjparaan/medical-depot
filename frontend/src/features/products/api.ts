import { api } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'
import type { AdminProduct, Category, ProductInput, StockMovement, StockMovementInput } from './types'

export type AdminProductFilters = {
  search?: string
  categoryId?: string
  lowStockOnly?: boolean
  page?: number
}

export const productsApi = {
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
}
