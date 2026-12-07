export type Role = 'Owner' | 'Staff' | 'Investor'
export type ProductType = 'Pharmacy' | 'MedicalEquipment'
export type StockReason = 'Received' | 'Sold' | 'Adjustment' | 'Damaged' | 'Expired' | 'Returned'
export type InquiryStatus = 'New' | 'Contacted' | 'Closed'

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

// ---- auth & users ----
export interface Me {
  id: string
  username: string
  fullName: string
  roles: Role[]
}
export interface LoginResponse extends Me {
  accessToken: string
  expiresAt: string
}
export interface UserSummary {
  id: string
  username: string
  fullName: string
  roles: Role[]
}
export interface CreateUserInput {
  username: string
  fullName: string
  password: string
  role: 'Staff' | 'Investor'
}

// ---- system settings ----
export interface SystemSetting {
  id: string
  name: string
  value: string
  remarks: string | null
  modifiedOn: string
}
export interface CreateSettingInput {
  name: string
  value: string
  remarks: string | null
}
/** One changed row in the bulk save; the name is fixed so it is never sent. */
export interface SettingUpdate {
  id: string
  value: string
  remarks: string | null
}

// ---- public catalog ----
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

// ---- inquiries ----
export interface CreateInquiryRequest {
  customerName: string
  phone: string
  email: string | null
  message: string | null
  items: { productId: string; quantity: number }[]
}
export interface InquiryCreated {
  id: string
  requiresPrescription: boolean
}
export interface InquiryLine {
  productId: string
  productName: string
  quantity: number
  isPrescriptionOnly: boolean
}
export interface Inquiry {
  id: string
  customerName: string
  phone: string
  email: string | null
  message: string | null
  status: InquiryStatus
  createdAt: string
  items: InquiryLine[]
}

// ---- staff catalog & stock ----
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

// ---- dashboard ----
export interface LowStockItem {
  productId: string
  sku: string
  name: string
  stockOnHand: number
  reorderLevel: number
}
export interface DashboardSummary {
  totalProducts: number
  publishedProducts: number
  unitsOnHand: number
  inventoryCostValue: number
  inventoryRetailValue: number
  lowStockCount: number
  outOfStockCount: number
  openInquiries: number
  lowStock: LowStockItem[]
}
