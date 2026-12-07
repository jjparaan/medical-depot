import { describe, expect, it } from 'vitest'
import { canOpenAdminPath, defaultAdminPath } from './access'

describe('canOpenAdminPath', () => {
  it.each([
    ['/admin', ['Investor'], true],
    ['/admin/products/new', ['Staff'], true],
    ['/admin/products', ['Investor'], false],
    ['/admin/inquiries', ['Investor'], false],
    ['/admin/dashboard', ['Staff'], false],
    ['/admin/dashboard', ['Investor'], true],
    ['/admin/users', ['Staff'], false],
    ['/admin/users', ['Investor'], false],
    ['/admin/users', ['Owner'], true],
    ['/admin/system-config', ['Owner'], true],
    ['/admin/system-config', ['Staff'], false],
    ['/admin/system-config', ['Investor'], false],
    ['/admin/system-config', ['Staff', 'Investor'], false],
    ['/adminfoo', ['Owner'], false],
    ['/admin/login', ['Owner'], false],
    ['/products/abc', ['Owner'], false],
  ] as const)('%s for %j -> %s', (path, roles, expected) => {
    expect(canOpenAdminPath(path, [...roles])).toBe(expected)
  })
})

describe('defaultAdminPath', () => {
  it.each([
    [['Owner'], '/admin/dashboard'],
    [['Investor'], '/admin/dashboard'],
    [['Staff'], '/admin/products'],
    [['Staff', 'Owner'], '/admin/dashboard'],
    [[], '/admin/login'],
  ] as const)('%j lands on %s', (roles, expected) => {
    expect(defaultAdminPath([...roles])).toBe(expected)
  })
})
