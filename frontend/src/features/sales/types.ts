export type SaleStatus = 'Completed' | 'Voided'
/** Where a sale came from. `Inquiry` is set by the server for a sale recorded from an inquiry. */
export type SaleSource = 'WalkIn' | 'Phone' | 'Chat' | 'Other' | 'Inquiry'
export type WalkInSource = Exclude<SaleSource, 'Inquiry'>

export interface SaleLine {
  productId: string
  productName: string
  quantity: number
  unitPrice: number
  lineTotal: number
}

export interface Sale {
  id: string
  /** Null for a sale that did not come from an inquiry. */
  inquiryId: string | null
  source: SaleSource
  /** The inquiry's customer for an inquiry sale; otherwise what was entered, if anything. */
  customerName: string | null
  status: SaleStatus
  total: number
  soldAt: string
  soldBy: string
  voidedAt: string | null
  voidedBy: string | null
  voidReason: string | null
  lines: SaleLine[]
}

/** One row of the Sales list. */
export interface SaleSummary {
  id: string
  source: SaleSource
  status: SaleStatus
  customerName: string | null
  inquiryId: string | null
  total: number
  units: number
  soldAt: string
  soldBy: string
}

/** A product as the New sale form offers it; `available` leaves out expired stock. */
export interface SaleProductOption {
  id: string
  name: string
  sku: string
  price: number
  available: number
}

/** A sale without an inquiry. The client creates the id, so sending it again cannot sell twice. */
export interface RecordWalkInSale {
  id: string
  source: WalkInSource
  customerName: string | null
  lines: { productId: string; quantity: number; unitPrice: number }[]
}

/** One inquiry line prefilled for the Mark as sold dialog: the asked quantity, the current price and the stock on hand. */
export interface SaleDraftItem {
  inquiryItemId: string
  productId: string
  productName: string
  quantity: number
  unitPrice: number
  onHand: number
}

export interface SaleDraft {
  items: SaleDraftItem[]
}

export interface RecordSaleLine {
  inquiryItemId: string
  quantity: number
  unitPrice: number
}

export type SalesPeriod = 'today' | '7d' | 'month' | 'all'

export interface SalesSummary {
  period: SalesPeriod
  from: string | null
  revenue: number
  cost: number
  profit: number
  margin: number | null
  salesCount: number
}
