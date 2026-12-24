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
  /** Outstanding units on placed purchase orders. */
  onOrder: number
  tracksExpiry: boolean
  seniorPwdDiscount: boolean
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
  tracksExpiry: boolean
  seniorPwdDiscount: boolean
}
export interface StockMovement {
  id: string
  quantityChange: number
  reason: StockReason
  note: string | null
  batchId: string | null
  lotNumber: string | null
  createdBy: string
  createdAt: string
}
export interface StockMovementInput {
  quantityChange: number
  reason: StockReason
  note: string | null
  batchId?: string | null
  lotNumber?: string | null
  expiryDate?: string | null
}

export type BatchStatus = 'Ok' | 'ExpiringSoon' | 'Expired'
export interface Batch {
  id: string
  lotNumber: string
  /** yyyy-MM-dd, or null for an opening batch nobody has dated yet. */
  expiryDate: string | null
  quantity: number
  status: BatchStatus
}
export interface BatchInput {
  lotNumber: string
  expiryDate: string | null
}
