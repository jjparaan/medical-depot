export type PurchaseOrderStatus = 'Draft' | 'Ordered' | 'PartlyReceived' | 'Received' | 'Cancelled'

export interface Supplier {
  id: string
  name: string
  contactPerson: string | null
  phone: string | null
  email: string | null
  notes: string | null
  isActive: boolean
}

export interface SupplierInput {
  name: string
  contactPerson: string | null
  phone: string | null
  email: string | null
  notes: string | null
  /** Always sent: the server reads a missing value as active. */
  isActive: boolean
}

export interface OrderSummary {
  id: string
  number: string
  supplierName: string
  status: PurchaseOrderStatus
  closedShort: boolean
  expectedOn: string | null
  total: number
  orderedUnits: number
  receivedUnits: number
  createdAt: string
}

export interface OrderLine {
  id: string
  productId: string
  productName: string
  sku: string
  tracksExpiry: boolean
  quantity: number
  unitCost: number
  receivedQuantity: number
}

export interface Receipt {
  id: string
  productName: string
  quantity: number
  lotNumber: string | null
  createdBy: string
  createdAt: string
}

export interface Order {
  id: string
  number: string
  supplierId: string
  supplierName: string
  status: PurchaseOrderStatus
  closedShort: boolean
  expectedOn: string | null
  notes: string | null
  total: number
  createdBy: string
  createdAt: string
  orderedAt: string | null
  lines: OrderLine[]
  receipts: Receipt[]
}

export interface OrderInput {
  supplierId: string
  expectedOn: string | null
  notes: string | null
  lines: { productId: string; quantity: number; unitCost: number }[]
}

export interface ProductOption {
  id: string
  name: string
  sku: string
  costPrice: number
  tracksExpiry: boolean
}

/** The status changes that are a POST with no body. */
export type OrderAction = 'order' | 'cancel' | 'close'

export interface ReceiptLineInput {
  lineId: string
  quantity: number
  /** Sent only for a product that tracks expiry. */
  lotNumber?: string | null
  expiryDate?: string | null
}
