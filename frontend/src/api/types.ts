import type { PermissionKey, Role } from '@/features/auth'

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
export interface PermissionInfo {
  key: PermissionKey
  label: string
  description: string
  /** System Config and Roles: only the SuperAdmin role can hold them, so no other role's box can be ticked. */
  superAdminOnly: boolean
}
export interface RoleAccess {
  name: Role
  /** SuperAdmin: always has every permission and cannot be edited. */
  locked: boolean
  permissions: PermissionKey[]
  userCount: number
}
export interface RolesMatrix {
  permissions: PermissionInfo[]
  roles: RoleAccess[]
}
/** One changed role in the bulk save. */
export interface RoleUpdate {
  name: Role
  permissions: PermissionKey[]
}
export interface SystemSetting {
  id: string
  name: string
  value: string
  remarks: string | null
  modifiedOn: string
}
export interface CreateSettingInput {
  name: string
  value: string
  remarks: string | null
}
/** One changed row in the bulk save; the name is fixed so it is never sent. */
export interface SettingUpdate {
  id: string
  value: string
  remarks: string | null
}
