import { api } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'
import type { Inquiry, InquiryCustomer, InquiryNote, InquiryStatus } from './types'

export type InquiryFilters = { status?: InquiryStatus; followUp?: 'due'; search?: string; page?: number }

// The staff inbox. The public submission lives in the inquiry-cart slice (`inquiryApi`).
export const adminInquiriesApi = {
  inquiries: (filters: InquiryFilters) => api<Paged<Inquiry>>('/admin/inquiries', { query: filters }),
  customers: (filters: InquiryFilters) => api<Paged<InquiryCustomer>>('/admin/inquiries/customers', { query: filters }),
  followUpCount: () => api<{ due: number }>('/admin/inquiries/follow-up-count'),
  updateInquiryStatus: (id: string, status: InquiryStatus) =>
    api<Inquiry>(`/admin/inquiries/${id}/status`, { method: 'PUT', body: { status } }),
  updateInquiriesStatus: (ids: string[], status: InquiryStatus) =>
    api<{ updated: number }>('/admin/inquiries/status', { method: 'PUT', body: { ids, status } }),
  addNote: (id: string, text: string) => api<InquiryNote>(`/admin/inquiries/${id}/notes`, { method: 'POST', body: { text } }),
  setFollowUp: (id: string, followUpOn: string | null) =>
    api<Inquiry>(`/admin/inquiries/${id}/follow-up`, { method: 'PUT', body: { followUpOn } }),
}
