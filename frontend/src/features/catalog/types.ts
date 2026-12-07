import type { ProductType } from '@/shared/api/types'

export interface CatalogCategory {
  id: string
  name: string
  slug: string
  productCount: number
}
export interface CatalogProduct {
  id: string
  slug: string
  name: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  categoryName: string
  productType: ProductType
  price: number
  isPrescriptionOnly: boolean
  imageUrl: string | null
  inStock: boolean
}
