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
