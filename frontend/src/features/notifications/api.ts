import { api } from '@/shared/api/client'
import type { NotificationKey, Notifications } from './types'

export const notificationsApi = {
  get: () => api<Notifications>('/notifications'),
  markRead: (items: NotificationKey[]) => api<void>('/notifications/read', { method: 'POST', body: { items } }),
  markAllRead: () => api<void>('/notifications/read-all', { method: 'POST' }),
}
