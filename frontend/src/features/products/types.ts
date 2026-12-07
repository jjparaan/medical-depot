import type { ProductType } from '@/shared/api/types'

export type StockReason = 'Received' | 'Sold' | 'Adjustment' | 'Damaged' | 'Expired' | 'Returned'
export interface Category {
  id: string
  name: string
  slug: string
}
export interface AdminProduct {
  id: string
  sku: string
  name: string
  slug: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  categoryName: string
  productType: ProductType
  price: number
  costPrice: number
  isPrescriptionOnly: boolean
  isPublished: boolean
  imageUrl: string | null
  reorderLevel: number
  stockOnHand: number
  createdAt: string
  updatedAt: string
}
export interface ProductInput {
  sku: string
  name: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  productType: ProductType
  price: number
  costPrice: number
  isPrescriptionOnly: boolean
  isPublished: boolean
  imageUrl: string | null
  reorderLevel: number
}
export interface StockMovement {
  id: string
  quantityChange: number
  reason: StockReason
  note: string | null
  createdBy: string
  createdAt: string
}
export interface StockMovementInput {
  quantityChange: number
  reason: StockReason
  note: string | null
}
