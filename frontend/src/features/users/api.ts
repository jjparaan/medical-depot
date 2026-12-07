import { api } from '@/shared/api/client'
import type { CreateUserInput, UserSummary } from './types'

export const usersApi = {
  users: () => api<UserSummary[]>('/admin/users'),
  createUser: (input: CreateUserInput) => api<UserSummary>('/admin/users', { method: 'POST', body: input }),
}
