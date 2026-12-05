import { describe, expect, it } from 'vitest'
import { canOpenAdminPath } from './access'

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
    ['/adminfoo', ['Owner'], false],
    ['/admin/login', ['Owner'], false],
    ['/products/abc', ['Owner'], false],
  ] as const)('%s for %j -> %s', (path, roles, expected) => {
    expect(canOpenAdminPath(path, [...roles])).toBe(expected)
  })
})
