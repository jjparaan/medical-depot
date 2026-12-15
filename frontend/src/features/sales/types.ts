export type SaleStatus = 'Completed' | 'Voided'

export interface SaleLine {
  productId: string
  productName: string
  quantity: number
  unitPrice: number
  lineTotal: number
}

export interface Sale {
  id: string
  inquiryId: string
  status: SaleStatus
  total: number
  soldAt: string
  soldBy: string
  voidedAt: string | null
  voidedBy: string | null
  voidReason: string | null
  lines: SaleLine[]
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
