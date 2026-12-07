export type InquiryStatus = 'New' | 'Contacted' | 'Closed'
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
