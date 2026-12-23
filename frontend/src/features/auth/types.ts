/** A role name. The four built-in roles are SuperAdmin, Owner, Staff and Investor; a SuperAdmin can add others. */
export type Role = string
/** A permission is a module: it grants the module's screens and its API. */
export type PermissionKey = 'dashboard' | 'products' | 'purchasing' | 'inquiries' | 'record_sales' | 'sales' | 'reports' | 'users' | 'system_config' | 'roles' | 'audit'
export interface Me {
  id: string
  username: string
  fullName: string
  roles: Role[]
  /** Computed live by the server for this user's roles, in menu order. */
  permissions: PermissionKey[]
}
export interface LoginResponse extends Me {
  accessToken: string
  expiresAt: string
}
