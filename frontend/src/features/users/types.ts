import type { Role } from '@/features/auth'

export interface UserSummary {
  id: string
  username: string
  fullName: string
  roles: Role[]
}
export interface CreateUserInput {
  username: string
  fullName: string
  password: string
  role: 'Staff' | 'Investor'
}
