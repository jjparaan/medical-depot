import { api } from '@/shared/api/client'
import type { CreateUserInput, UpdateUserInput, User } from './types'

export const usersApi = {
  users: () => api<User[]>('/admin/users'),
  createUser: (input: CreateUserInput) => api<User>('/admin/users', { method: 'POST', body: input }),
  updateUser: (id: string, input: UpdateUserInput) =>
    api<User>(`/admin/users/${encodeURIComponent(id)}`, { method: 'PUT', body: input }),
  resetPassword: (id: string, newPassword: string) =>
    api<void>(`/admin/users/${encodeURIComponent(id)}/password`, { method: 'POST', body: { newPassword } }),
}
