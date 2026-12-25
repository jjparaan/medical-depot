import type { PermissionKey } from './types'

/** A sidebar heading that folds related modules away. Its modules must sit next to each other in `modulePaths`. */
export type ModuleGroup = 'Inventory' | 'Sales' | 'Administration'

export interface ModuleLink {
  permission: PermissionKey
  path: string
  label: string
  group?: ModuleGroup
}

/** Where each permission's module lives and what its sidebar link says, in menu order (also the order a signed-in user is sent to their first screen). */
export const modulePaths: ModuleLink[] = [
  { permission: 'dashboard', path: '/admin/dashboard', label: 'Dashboard' },
  { permission: 'products', path: '/admin/products', label: 'Products', group: 'Inventory' },
  { permission: 'purchasing', path: '/admin/purchasing', label: 'Purchasing', group: 'Inventory' },
  { permission: 'inquiries', path: '/admin/inquiries', label: 'Inquiries' },
  { permission: 'record_sales', path: '/admin/sales', label: 'Sales list', group: 'Sales' },
  { permission: 'record_sales', path: '/admin/sales/cash-count', label: 'Cash count', group: 'Sales' },
  { permission: 'reports', path: '/admin/reports', label: 'Reports' },
  { permission: 'users', path: '/admin/users', label: 'Users', group: 'Administration' },
  { permission: 'system_config', path: '/admin/system-config', label: 'System Config', group: 'Administration' },
  { permission: 'roles', path: '/admin/roles', label: 'Roles', group: 'Administration' },
  { permission: 'audit', path: '/admin/audit', label: 'Audit log', group: 'Administration' },
]

/** Where a user with no module at all is sent (inside the admin layout, so Sign out still works). */
export const NO_ACCESS_PATH = '/admin/no-access'

const isUnder = (path: string, prefix: string) => path === prefix || path.startsWith(`${prefix}/`)

/**
 * True when `path` is an admin page (not the login page) that a user holding these permissions may open.
 * Paths outside the modules (the /admin redirect, the no-access page) are open to any signed-in user.
 */
export function canOpenAdminPath(path: string, permissions: PermissionKey[]): boolean {
  if (!isUnder(path, '/admin') || isUnder(path, '/admin/login')) return false
  const module = modulePaths.find((m) => isUnder(path, m.path))
  return !module || permissions.includes(module.permission)
}

/** Where a signed-in user lands: the first module they hold, in menu order, or the no-access page when they hold none. */
export function defaultAdminPath(permissions: PermissionKey[]): string {
  return modulePaths.find((m) => permissions.includes(m.permission))?.path ?? NO_ACCESS_PATH
}
