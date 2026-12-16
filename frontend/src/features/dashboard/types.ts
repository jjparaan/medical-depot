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
  followUpsDue: number
  lowStock: LowStockItem[]
}
