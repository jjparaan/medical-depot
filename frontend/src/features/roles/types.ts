import type { PermissionKey, Role } from '@/features/auth'

export interface PermissionInfo {
  key: PermissionKey
  label: string
  description: string
  /** System Config and Roles: only the SuperAdmin role can hold them, so no other role's box can be ticked. */
  superAdminOnly: boolean
  /** Users: only the Owner and SuperAdmin roles can hold it, so Staff, Investor and custom roles' boxes cannot be ticked. */
  ownerOrAbove: boolean
}
export interface RoleAccess {
  name: Role
  /** SuperAdmin: always has every permission and cannot be edited. */
  locked: boolean
  /** SuperAdmin, Owner, Staff and Investor: cannot be deleted. Every other role is custom. */
  builtIn: boolean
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
