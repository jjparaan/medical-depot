import { api } from '@/shared/api/client'
import type { DemandStockRow, InquiryVolume, OpenInquiries, RangeValue, ReportOptions, TopInquiredRow } from './types'

const withRange = (range: RangeValue) => ({ query: { range: String(range) } })

export const reportsApi = {
  options: () => api<ReportOptions>('/admin/reports/options'),
  topInquired: (range: RangeValue) => api<TopInquiredRow[]>('/admin/reports/top-inquired', withRange(range)),
  demandVsStock: (range: RangeValue) => api<DemandStockRow[]>('/admin/reports/demand-vs-stock', withRange(range)),
  inquiryVolume: (range: RangeValue) => api<InquiryVolume>('/admin/reports/inquiry-volume', withRange(range)),
  openInquiries: () => api<OpenInquiries>('/admin/reports/open-inquiries'),
}
