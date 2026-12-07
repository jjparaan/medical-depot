import { api } from '@/shared/api/client'
import type { CatalogCategory, CatalogProduct } from './types'
import type { Paged, ProductType } from '@/shared/api/types'

export interface CatalogFilters {
  q?: string
  categoryId?: string
  type?: ProductType
  page?: number
}

export const catalogApi = {
  categories: () => api<CatalogCategory[]>('/catalog/categories'),
  products: ({ q, categoryId, type, page }: CatalogFilters) =>
    api<Paged<CatalogProduct>>('/catalog/products', { query: { search: q, categoryId, type, page } }),
  product: (slug: string) => api<CatalogProduct>(`/catalog/products/${encodeURIComponent(slug)}`),
}
