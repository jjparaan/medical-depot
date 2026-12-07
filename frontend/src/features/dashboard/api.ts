import { api } from '@/shared/api/client'
import type { DashboardSummary } from './types'

export const dashboardApi = {
  dashboard: () => api<DashboardSummary>('/admin/dashboard/summary'),
}
