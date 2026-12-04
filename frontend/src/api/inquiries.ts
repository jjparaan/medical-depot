import { api } from './client'
import type { CreateInquiryRequest, InquiryCreated } from './types'

export const inquiryApi = {
  create: (input: CreateInquiryRequest) => api<InquiryCreated>('/inquiries', { method: 'POST', body: input }),
}
