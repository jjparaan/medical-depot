export interface LowStockItem {
  productId: string
  sku: string
  name: string
  stockOnHand: number
  reorderLevel: number
}
export interface ExpiryListItem {
  productId: string
  productName: string
  sku: string
  batchId: string
  lotNumber: string
  expiryDate: string
  quantity: number
  daysLeft: number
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
  followUpsDue: number
  expiredBatches: number
  expiredUnits: number
  expiringSoonBatches: number
  expiringSoonUnits: number
  lowStock: LowStockItem[]
  expiryList: ExpiryListItem[]
}
