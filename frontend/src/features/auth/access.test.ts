import { describe, expect, it } from 'vitest'
import { allPermissions, defaultPermissions } from '@/shared/test/auth'
import { NO_ACCESS_PATH, canOpenAdminPath, defaultAdminPath } from './access'

describe('canOpenAdminPath', () => {
  it.each([
    ['/admin', ['dashboard'], true],
    ['/admin', [], true],
    ['/admin/no-access', [], true],
    ['/admin/products/new', ['products'], true],
    ['/admin/products', ['dashboard'], false],
    ['/admin/products', ['inquiries'], false],
    ['/admin/inquiries', ['dashboard'], false],
    ['/admin/inquiries', ['inquiries'], true],
    ['/admin/dashboard', ['products'], false],
    ['/admin/dashboard', ['dashboard'], true],
    ['/admin/reports', ['reports'], true],
    ['/admin/reports', ['dashboard'], false],
    ['/admin/users', ['products', 'inquiries'], false],
    ['/admin/users', ['users'], true],
    ['/admin/system-config', ['dashboard', 'products', 'inquiries', 'users'], false],
    ['/admin/system-config', ['system_config'], true],
    ['/admin/roles', ['system_config'], false],
    ['/admin/roles/anything', ['roles'], true],
    ['/admin/roles', ['roles'], true],
    ['/admin/purchasing', ['purchasing'], true],
    ['/admin/purchasing/orders/new', ['purchasing'], true],
    ['/admin/purchasing', ['products'], false],
    ['/admin/sales', ['record_sales'], true],
    ['/admin/sales/new', ['record_sales'], true],
    ['/admin/sales', ['sales', 'inquiries'], false], // `sales` alone has no page
    ['/admin/audit', ['audit'], true],
    ['/admin/audit', ['roles', 'users'], false],
    ['/admin/audit/anything', ['audit'], true],
    ['/adminfoo', ['roles'], false],
    ['/admin/login', ['roles'], false],
    ['/products/abc', ['products'], false],
  ] as const)('%s for %j -> %s', (path, permissions, expected) => {
    expect(canOpenAdminPath(path, [...permissions])).toBe(expected)
  })

  it('follows each role\'s default grants', () => {
    expect(canOpenAdminPath('/admin/system-config', defaultPermissions.Owner)).toBe(false)
    expect(canOpenAdminPath('/admin/roles', defaultPermissions.Owner)).toBe(false)
    expect(canOpenAdminPath('/admin/users', defaultPermissions.Owner)).toBe(true)
    expect(canOpenAdminPath('/admin/audit', defaultPermissions.Owner)).toBe(true)
    expect(canOpenAdminPath('/admin/audit', defaultPermissions.SuperAdmin)).toBe(true)
    expect(canOpenAdminPath('/admin/audit', defaultPermissions.Staff)).toBe(false)
    expect(canOpenAdminPath('/admin/audit', defaultPermissions.Investor)).toBe(false)
    expect(canOpenAdminPath('/admin/system-config', defaultPermissions.SuperAdmin)).toBe(true)
    expect(canOpenAdminPath('/admin/roles', defaultPermissions.SuperAdmin)).toBe(true)
  })
})

describe('defaultAdminPath', () => {
  it.each([
    [['dashboard', 'products', 'inquiries', 'users'], '/admin/dashboard'],
    [['products', 'inquiries'], '/admin/products'],
    [['dashboard'], '/admin/dashboard'],
    [['inquiries'], '/admin/inquiries'],
    [['users'], '/admin/users'],
    [['reports'], '/admin/reports'],
    [['reports', 'users'], '/admin/reports'], // menu order puts Reports before Users
    [['dashboard', 'reports'], '/admin/dashboard'],
    [['system_config'], '/admin/system-config'],
    [['roles'], '/admin/roles'],
    [['purchasing'], '/admin/purchasing'],
    [['purchasing', 'inquiries'], '/admin/purchasing'],
    [['record_sales', 'reports'], '/admin/sales'],
    [['sales'], '/admin/no-access'],
    [['audit'], '/admin/audit'],
    [['audit', 'roles'], '/admin/roles'], // menu order puts Audit log last
    [['roles', 'system_config', 'users'], '/admin/users'], // menu order, not the order they are listed in
    [[], '/admin/no-access'],
  ] as const)('%j lands on %s', (permissions, expected) => {
    expect(defaultAdminPath([...permissions])).toBe(expected)
  })

  it('sends every role to its first module and a role with nothing to the no-access page', () => {
    expect(defaultAdminPath(allPermissions)).toBe('/admin/dashboard')
    expect(defaultAdminPath(defaultPermissions.Staff)).toBe('/admin/products')
    expect(defaultAdminPath([])).toBe(NO_ACCESS_PATH)
  })
})
