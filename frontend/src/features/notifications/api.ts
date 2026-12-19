import { api } from '@/shared/api/client'
import type { Notifications } from './types'

export const notificationsApi = {
  get: () => api<Notifications>('/notifications'),
}
