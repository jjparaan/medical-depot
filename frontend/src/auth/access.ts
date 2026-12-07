import type { Role } from '../api/types'

/** Role sets from the spec's access matrix (section 3.2); the route table in App.tsx uses them too. */
export const staffRoles: Role[] = ['Owner', 'Staff']
export const financialRoles: Role[] = ['Owner', 'Investor']
export const ownerRoles: Role[] = ['Owner']

/** Admin areas that are restricted to certain roles. Everything else under /admin is open to any signed-in user. */
const restricted: { prefix: string; roles: Role[] }[] = [
  { prefix: '/admin/products', roles: staffRoles },
  { prefix: '/admin/inquiries', roles: staffRoles },
  { prefix: '/admin/dashboard', roles: financialRoles },
  { prefix: '/admin/users', roles: ownerRoles },
  { prefix: '/admin/system-config', roles: ownerRoles },
]

const isUnder = (path: string, prefix: string) => path === prefix || path.startsWith(`${prefix}/`)

/** True when `path` is an admin page (not the login page) that a user with these roles may open. */
export function canOpenAdminPath(path: string, roles: Role[]): boolean {
  if (!isUnder(path, '/admin') || isUnder(path, '/admin/login')) return false
  const rule = restricted.find((r) => isUnder(path, r.prefix))
  return !rule || rule.roles.some((role) => roles.includes(role))
}

/** Where a signed-in user lands: staff work in Products, the owner and investors start on the Dashboard. */
export function defaultAdminPath(roles: Role[]): string {
  if (roles.includes('Owner') || roles.includes('Investor')) return '/admin/dashboard'
  if (roles.includes('Staff')) return '/admin/products'
  return '/admin/login'
}
