import type { Role } from '@/features/auth'

export interface User {
  id: string
  username: string
  fullName: string
  roles: Role[]
  isActive: boolean
  /** Computed by the server for the signed-in caller; the only thing the UI uses to decide whether to offer Edit. */
  canManage: boolean
}
export interface CreateUserInput {
  username: string
  fullName: string
  password: string
  role: 'Staff' | 'Investor'
}
export interface UpdateUserInput {
  fullName: string
  /** Staff or Investor for those accounts; an Owner account sends its current role (Owner) unchanged. */
  role: string
  isActive: boolean
}
