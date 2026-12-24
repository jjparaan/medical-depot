import { api } from '@/shared/api/client'
import type {
  DailySales,
  DemandStockRow,
  InquiryVolume,
  OpenInquiries,
  RangeValue,
  ReportOptions,
  SalesDay,
  TopInquiredRow,
} from './types'

const withRange = (range: RangeValue) => ({ query: { range: String(range) } })

export const reportsApi = {
  options: () => api<ReportOptions>('/admin/reports/options'),
  topInquired: (range: RangeValue) => api<TopInquiredRow[]>('/admin/reports/top-inquired', withRange(range)),
  demandVsStock: (range: RangeValue) => api<DemandStockRow[]>('/admin/reports/demand-vs-stock', withRange(range)),
  inquiryVolume: (range: RangeValue) => api<InquiryVolume>('/admin/reports/inquiry-volume', withRange(range)),
  openInquiries: () => api<OpenInquiries>('/admin/reports/open-inquiries'),
  dailySales: (from: string, to: string) => api<DailySales>('/admin/reports/sales', { query: { from, to } }),
  salesDay: (day: string) => api<SalesDay>(`/admin/reports/sales/${day}`),
}
