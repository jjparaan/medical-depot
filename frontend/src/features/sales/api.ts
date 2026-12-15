import type { RecordSaleLine, Sale, SaleDraft, SalesPeriod, SalesSummary } from './types'
import { api } from '@/shared/api/client'

export const salesApi = {
  draft: (inquiryId: string) => api<SaleDraft>(`/admin/inquiries/${inquiryId}/sale-draft`),
  record: (inquiryId: string, lines: RecordSaleLine[]) =>
    api<Sale>(`/admin/inquiries/${inquiryId}/sale`, { method: 'POST', body: { lines } }),
  void: (saleId: string, reason: string) => api<Sale>(`/admin/sales/${saleId}/void`, { method: 'POST', body: { reason } }),
  summary: (period: SalesPeriod) => api<SalesSummary>('/admin/sales/summary', { query: { period } }),
}
