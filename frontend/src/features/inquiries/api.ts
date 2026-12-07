import { api } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'
import type { Inquiry, InquiryCustomer, InquiryStatus } from './types'

export type InquiryFilters = { status?: InquiryStatus; search?: string; page?: number }

// The staff inbox. The public submission lives in the inquiry-cart slice (`inquiryApi`).
export const adminInquiriesApi = {
  inquiries: (filters: InquiryFilters) => api<Paged<Inquiry>>('/admin/inquiries', { query: filters }),
  customers: (filters: InquiryFilters) => api<Paged<InquiryCustomer>>('/admin/inquiries/customers', { query: filters }),
  updateInquiryStatus: (id: string, status: InquiryStatus) =>
    api<Inquiry>(`/admin/inquiries/${id}/status`, { method: 'PUT', body: { status } }),
  updateInquiriesStatus: (ids: string[], status: InquiryStatus) =>
    api<{ updated: number }>('/admin/inquiries/status', { method: 'PUT', body: { ids, status } }),
}
