import type { Sale } from '@/features/sales'

export type InquiryStatus = 'New' | 'Contacted' | 'Closed'
export interface InquiryLine {
  productId: string
  productName: string
  quantity: number
  isPrescriptionOnly: boolean
}
export interface InquiryNote {
  id: string
  text: string
  /** ISO timestamp. */
  createdAt: string
  authorName: string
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
  /** The sale made from this inquiry, or null when it has none (a voided sale is not returned). */
  sale: Sale | null
  /** The day to call this customer back (yyyy-MM-dd, Philippine calendar day), or null. Always null once Closed. */
  followUpOn: string | null
  /** Append-only remarks, newest first. */
  notes: InquiryNote[]
}

/** One customer as the staff inbox sees them: inquiries grouped server-side by matching phone number or email. */
export interface InquiryCustomer {
  /** Opaque, stable id of the group. */
  key: string
  /** Name on the most recent inquiry. */
  customerName: string
  /** Distinct phone strings as typed, most recent first. */
  phones: string[]
  /** Distinct emails, most recent first (may be empty). */
  emails: string[]
  /** Counts cover the customer's whole history, regardless of the status/search filter. */
  totalInquiries: number
  newCount: number
  contactedCount: number
  closedCount: number
  /** ISO date of the newest inquiry in the group. */
  latestAt: string
  /** Only the inquiries matching the current status/search filter, newest first. */
  inquiries: Inquiry[]
}
