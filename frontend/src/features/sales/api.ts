import type {
  CashCount,
  CashCountInput,
  Discount,
  PaymentClaim,
  RecordSaleLine,
  RecordWalkInSale,
  Sale,
  SaleDraft,
  SaleProductOption,
  SalesPeriod,
  SalesSummary,
  SaleSummary,
  StoreInfo,
  TodaysCashCount,
} from './types'
import { api } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'

interface SalesQuery {
  /** Left out for someone who may see only today's sales. */
  period?: SalesPeriod
  source?: string
  discount?: string
  /** A method, or 'none' for the sales with none recorded. */
  payment?: string
  search?: string
  page: number
  sort?: string
  dir?: string
}

interface CashCountsQuery {
  from?: string
  to?: string
  page: number
  sort?: string
  dir?: string
}

export const salesApi = {
  todaysCashCount: () => api<TodaysCashCount>('/admin/cash-counts/today'),
  saveCashCount: (count: CashCountInput) => api<CashCount>('/admin/cash-counts/today', { method: 'PUT', body: count }),
  cashCounts: (query: CashCountsQuery) => api<Paged<CashCount>>('/admin/cash-counts', { query: { ...query } }),
  draft: (inquiryId: string) => api<SaleDraft>(`/admin/inquiries/${inquiryId}/sale-draft`),
  record: (inquiryId: string, lines: RecordSaleLine[], claim: PaymentClaim & { discount?: Discount; invoiceNumber?: string }) =>
    api<Sale>(`/admin/inquiries/${inquiryId}/sale`, { method: 'POST', body: { lines, ...claim } }),
  storeInfo: () => api<StoreInfo>('/admin/sales/store-info'),
  list: (query: SalesQuery) => api<Paged<SaleSummary>>('/admin/sales', { query: { ...query } }),
  get: (id: string) => api<Sale>(`/admin/sales/${id}`),
  /** Answers with the sale; when the id was recorded before, with that sale as it is now (possibly voided). */
  recordWalkIn: (sale: RecordWalkInSale) => api<Sale>('/admin/sales', { method: 'POST', body: sale }),
  productOptions: (search: string) => api<SaleProductOption[]>('/admin/sales/product-options', { query: { search } }),
  void: (saleId: string, reason: string) => api<Sale>(`/admin/sales/${saleId}/void`, { method: 'POST', body: { reason } }),
  changePayment: (saleId: string, payment: PaymentClaim) =>
    api<Sale>(`/admin/sales/${saleId}/payment`, { method: 'PUT', body: payment }),
  summary: (period: SalesPeriod) => api<SalesSummary>('/admin/sales/summary', { query: { period } }),
}
