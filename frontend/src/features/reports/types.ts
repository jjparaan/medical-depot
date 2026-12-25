import type { CashCount, PaymentMethod } from '@/features/sales'

/** A report period: the last N days, or everything. */
export type RangeValue = number | 'all'

export interface ReportOptions {
  rangeDays: number[]
  defaultDays: number
}

export interface TopInquiredRow {
  productId: string
  name: string
  inquiries: number
  units: number
  /** Inquiries in the period just before this one; null for all time. */
  previousInquiries: number | null
}

export interface DemandStockRow {
  productId: string
  sku: string
  name: string
  stockOnHand: number
  reorderLevel: number
  status: 'Out' | 'Low'
  inquiries: number
  units: number
}

export type BucketSize = 'Day' | 'Week'

export interface VolumeBucket {
  /** The bucket's first day, "yyyy-MM-dd" (Philippine time; a Monday for weekly buckets). */
  start: string
  count: number
}

export interface InquiryVolume {
  total: number
  granularity: BucketSize
  buckets: VolumeBucket[]
  /** Inquiries per weekday, Monday first. */
  weekdays: number[]
  /** Inquiries in the period of the same length just before this one; null for all time. */
  previousTotal: number | null
}

export interface OpenInquiryRow {
  id: string
  customerName: string
  status: 'New' | 'Contacted'
  createdAt: string
  ageHours: number
  itemCount: number
}

export interface OpenInquiries {
  under1Day: number
  oneToThreeDays: number
  threeToSevenDays: number
  sevenDaysOrMore: number
  oldest: OpenInquiryRow[]
}

/** Money and count of completed sales. */
export interface SalesTotals {
  salesCount: number
  revenue: number
  vatRemoved: number
  discount: number
  cost: number
  profit: number
}

export interface DailySalesRow extends SalesTotals {
  /** A Philippine calendar day, "yyyy-MM-dd". */
  date: string
  /** The day's cash count in short; null when the day was not counted. */
  cash: DayCash | null
}

export interface DayCash {
  /** As compared with when counted. */
  difference: number
  /** Against the sales on record now. */
  differenceNow: number
  salesChanged: boolean
}

export interface PaymentRow {
  /** Null for sales without a recorded method. */
  method: PaymentMethod | null
  salesCount: number
  total: number
}

export interface DailySales {
  from: string
  to: string
  /** Every day of the range, newest first. */
  days: DailySalesRow[]
  total: SalesTotals
  /** Voided sales are left out, so these add up to the revenue. */
  payments: PaymentRow[]
}

export interface DaySaleRow {
  id: string
  soldAt: string
  customerName: string | null
  source: 'Inquiry' | 'WalkIn' | 'Phone' | 'Chat' | 'Other'
  discountType: 'Senior' | 'Pwd' | null
  /** A voided sale is listed but counted in no figure. */
  voided: boolean
  total: number
  soldBy: string
  paymentMethod: PaymentMethod | null
  paymentReference: string | null
}

export interface DayItemRow {
  productId: string
  name: string
  quantity: number
  revenue: number
  cost: number
  profit: number
}

export interface DayDiscountRow {
  type: 'Senior' | 'Pwd'
  salesCount: number
  vatRemoved: number
  discount: number
}

export interface SalesDay {
  date: string
  total: SalesTotals
  /** Oldest first. */
  sales: DaySaleRow[]
  items: DayItemRow[]
  discounts: DayDiscountRow[]
  payments: PaymentRow[]
  cashCount: CashCount | null
}
