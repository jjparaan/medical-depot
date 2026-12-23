import type { Me, PermissionKey, Role } from '@/features/auth'

export const allPermissions: PermissionKey[] = ['dashboard', 'products', 'purchasing', 'inquiries', 'record_sales', 'sales', 'reports', 'users', 'system_config', 'roles', 'audit']

/** What each role holds out of the box (the server's default grants; SuperAdmin holds everything). */
export const defaultPermissions: Record<Role, PermissionKey[]> = {
  SuperAdmin: allPermissions,
  Owner: ['dashboard', 'products', 'purchasing', 'inquiries', 'record_sales', 'sales', 'reports', 'users', 'audit'],
  Staff: ['products', 'purchasing', 'inquiries', 'record_sales'],
  Investor: ['dashboard', 'reports'],
}

/**
 * Pretends a user with the given role is signed in: stores a token and returns the /auth/me route for mockApi.
 * `permissions` defaults to the role's default grants; pass a list to model a changed (or emptied) role.
 */
export function signedIn(role: Role, fullName = `Test ${role}`, permissions: PermissionKey[] = defaultPermissions[role]) {
  localStorage.setItem('md.token', 'test-token')
  return {
    'GET /api/auth/me': (): Me => ({
      id: 'u1',
      username: role.toLowerCase(),
      fullName,
      roles: [role],
      permissions,
    }),
    // The top bar's bell asks for this in every admin test; nothing to report unless a test says otherwise.
    'GET /api/notifications': () => ({ items: [], unreadCount: 0, totalCount: 0 }),
  }
}
