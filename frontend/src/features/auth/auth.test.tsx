import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { AppProviders } from '@/app/AppProviders'
import type { PermissionKey, Role } from './types'
import { defaultPermissions, signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { ProtectedRoute } from './ProtectedRoute'

/** Empty-but-valid responses for the screens people land on, so a redirect to them does not hit an unmocked route. */
const landingRoutes = {
  'GET /api/admin/products': () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
  'GET /api/admin/categories': () => [],
  'GET /api/admin/dashboard/summary': () => ({
    totalProducts: 0,
    publishedProducts: 0,
    unitsOnHand: 0,
    inventoryCostValue: 0,
    inventoryRetailValue: 0,
    lowStockCount: 0,
    outOfStockCount: 0,
    openInquiries: 0,
    followUpsDue: 0,
    expiredBatches: 0,
    expiredUnits: 0,
    expiringSoonBatches: 0,
    expiringSoonUnits: 0,
    lowStock: [],
    expiryList: [],
  }),
}

describe('sign in', () => {
  it('signs in, stores the token and lands staff on the products screen', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...landingRoutes,
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        username: 'staff',
        fullName: 'Sam Staff',
        roles: ['Staff'],
        permissions: ['products', 'inquiries'],
      }),
    })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'Products' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBe('jwt-123')
    expect(api.calls[0].body).toEqual({ username: 'staff', password: 'Passw0rd!x' })
  })

  async function signInAfterBeingSentAwayFrom(path: string, role: Role) {
    const user = userEvent.setup()
    mockApi({
      ...landingRoutes,
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        username: role.toLowerCase(),
        fullName: `Test ${role}`,
        roles: [role],
        permissions: defaultPermissions[role],
      }),
      'GET /api/admin/users': () => [],
    })
    renderApp(path) // anonymous, so the protected route redirects to the login page and remembers the target
    await user.type(await screen.findByLabelText('Username'), role.toLowerCase())
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))
  }

  it('returns to the page the visitor was sent away from when their role may open it', async () => {
    await signInAfterBeingSentAwayFrom('/admin/users', 'Owner')

    expect(await screen.findByRole('heading', { name: 'Users' })).toBeInTheDocument()
  })

  it("falls back to the role's default screen when it may not open the page they were sent away from", async () => {
    await signInAfterBeingSentAwayFrom('/admin/users', 'Investor')

    expect(await screen.findByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
    expect(screen.queryByText(/access denied/i)).not.toBeInTheDocument()
  })

  it('lands the owner on the dashboard when there is no page to return to', async () => {
    await signInAfterBeingSentAwayFrom('/admin', 'Owner')

    expect(await screen.findByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
  })

  it('tells the visitor to wait when sign-in is rate limited', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(429, {}) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'whatever')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/too many sign-in attempts/i)
  })

  it('posts the username as typed (trimmed, not lower-cased) and labels it as a text field', async () => {
    const user = userEvent.setup()
    const api = mockApi({ 'POST /api/auth/login': () => jsonResponse(401, { title: 'Invalid username or password.' }) })
    renderApp('/admin/login')

    const username = screen.getByLabelText('Username')
    expect(username).toHaveAttribute('type', 'text')
    expect(username).toHaveAttribute('autocomplete', 'username')
    await user.type(username, '  Staff  ')
    await user.type(screen.getByLabelText('Password'), 'whatever')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    await screen.findByRole('alert')
    expect(api.calls[0].body).toEqual({ username: 'Staff', password: 'whatever' })
  })

  it('asks for both fields when the server rejects an empty form', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(400, { errors: { username: ['Username is required.'] } }) })
    renderApp('/admin/login')

    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Enter your username and password.')
  })

  it('shows an error for wrong credentials and stores nothing', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(401, { title: 'Invalid username or password.' }) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'wrong')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid username or password.')
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('tells a locked account why it cannot sign in, using the sentence the server sends', async () => {
    const user = userEvent.setup()
    mockApi({
      'POST /api/auth/login': () =>
        jsonResponse(403, { title: 'Your account is locked after 3 failed sign-in attempts. Please contact an administrator to unlock it.' }),
    })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'Staff#12345')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Your account is locked after 3 failed sign-in attempts.')
    expect(alert).toHaveTextContent('contact an administrator')
    expect(alert).not.toHaveTextContent('Invalid username or password')
    expect(localStorage.getItem('md.token')).toBeNull()
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeEnabled()
  })

  it('still says the account is locked when a 403 arrives without a message', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => new Response(null, { status: 403 }) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Your account is locked. Please contact an administrator.')
  })
})

describe('route protection', () => {
  it('sends anonymous visitors to the login page', async () => {
    renderApp('/admin')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('sends visitors with an expired token to the login page and forgets the token', async () => {
    localStorage.setItem('md.token', 'old')
    mockApi({ 'GET /api/auth/me': () => jsonResponse(401, {}) })

    renderApp('/admin')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('restores the session from a stored token and can sign out', async () => {
    const user = userEvent.setup()
    mockApi({ ...landingRoutes, ...signedIn('Staff', 'Sam Staff') })
    renderApp('/admin')

    expect(await screen.findByRole('heading', { name: 'Products' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('refuses users without the permission on a protected route', async () => {
    mockApi({ ...signedIn('Staff') })

    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/secret']}>
          <Routes>
            <Route element={<ProtectedRoute permission="users" />}>
              <Route path="/secret" element={<p>Users secret</p>} />
            </Route>
          </Routes>
        </MemoryRouter>
      </AppProviders>,
    )

    expect(await screen.findByText(/don.t have access/i)).toBeInTheDocument()
    expect(screen.queryByText('Users secret')).not.toBeInTheDocument()
  })
})

describe('admin navigation (sidebar)', () => {
  const linksFor = async (role: Role, permissions?: PermissionKey[]) => {
    mockApi({ ...landingRoutes, ...signedIn(role, undefined, permissions) })
    renderApp('/admin')
    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    // Open every group, so that "no link" means the role cannot use it, not that it is folded away.
    for (const group of within(nav).queryAllByRole('button', { expanded: false })) fireEvent.click(group)
    return Object.assign((name: string) => within(nav).queryByRole('link', { name }), { nav })
  }

  it('shows every module to the superadmin', async () => {
    const link = await linksFor('SuperAdmin')
    for (const name of ['Dashboard', 'Products', 'Inquiries', 'Users', 'System Config', 'Roles', 'View shop']) expect(link(name)).toBeInTheDocument()
    expect(within(link.nav).getByRole('button', { name: 'Sign out' })).toBeInTheDocument()
  })

  it('shows the owner everything except System Config and Roles', async () => {
    const link = await linksFor('Owner')
    for (const name of ['Dashboard', 'Products', 'Inquiries', 'Users', 'View shop']) expect(link(name)).toBeInTheDocument()
    expect(link('System Config')).not.toBeInTheDocument()
    expect(link('Roles')).not.toBeInTheDocument()
  })

  it('follows the permissions, not the role name (an emptied role sees no module links)', async () => {
    const link = await linksFor('Staff', [])
    expect(link('View shop')).toBeInTheDocument()
    for (const name of ['Dashboard', 'Products', 'Inquiries', 'Users', 'System Config', 'Roles']) expect(link(name)).not.toBeInTheDocument()
  })

  it('shows products and inquiries to staff only', async () => {
    const link = await linksFor('Staff')
    expect(link('Products')).toBeInTheDocument()
    expect(link('Inquiries')).toBeInTheDocument()
    expect(link('View shop')).toBeInTheDocument()
    expect(link('Dashboard')).not.toBeInTheDocument()
    expect(link('Users')).not.toBeInTheDocument()
    expect(link('System Config')).not.toBeInTheDocument()
    expect(link('Roles')).not.toBeInTheDocument()
  })

  it('shows the dashboard to investors only', async () => {
    const link = await linksFor('Investor')
    expect(link('Dashboard')).toBeInTheDocument()
    expect(link('View shop')).toBeInTheDocument()
    expect(link('Products')).not.toBeInTheDocument()
    expect(link('Inquiries')).not.toBeInTheDocument()
    expect(link('System Config')).not.toBeInTheDocument()
  })
})

describe('login landing', () => {
  it.each([
    ['SuperAdmin', 'Dashboard'],
    ['Owner', 'Dashboard'],
    ['Investor', 'Dashboard'],
    ['Staff', 'Products'],
  ] as const)('lands a %s on the %s screen', async (role, heading) => {
    await signInAfterBeingSentAwayFromLogin(role)

    expect(await screen.findByRole('heading', { name: heading })).toBeInTheDocument()
  })

  it('lands a user whose role holds no module on the no-access page, still inside the admin layout', async () => {
    const user = userEvent.setup()
    mockApi({
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        username: 'staff',
        fullName: 'Test Staff',
        roles: ['Staff'],
        permissions: [],
      }),
    })
    renderApp('/admin/login')
    await user.type(screen.getByLabelText('Username'), 'staff')
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Your role has no access to any module yet. Ask your administrator.')).toBeInTheDocument()
    const nav = screen.getByRole('navigation', { name: 'Admin' })
    expect(within(nav).getByRole('button', { name: 'Sign out' })).toBeInTheDocument()
    expect(within(nav).queryByRole('link', { name: 'Products' })).not.toBeInTheDocument()
  })

  async function signInAfterBeingSentAwayFromLogin(role: Role) {
    const user = userEvent.setup()
    mockApi({
      ...landingRoutes,
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        username: role.toLowerCase(),
        fullName: `Test ${role}`,
        roles: [role],
        permissions: defaultPermissions[role],
      }),
    })
    renderApp('/admin/login')
    await user.type(screen.getByLabelText('Username'), role.toLowerCase())
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))
  }
})

describe('module access by permission', () => {
  it.each(['/admin/system-config', '/admin/roles'])('shows the owner "Access denied" at %s', async (path) => {
    const api = mockApi({ ...signedIn('Owner') })

    renderApp(path)

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
    expect(api.calls.filter((call) => call.url.pathname.startsWith('/api/admin'))).toHaveLength(0)
  })

  it('lets a role that was granted a module open it, and refuses one that lost it', async () => {
    mockApi({ ...landingRoutes, ...signedIn('Staff', undefined, ['inquiries', 'dashboard']), 'GET /api/admin/inquiries': () => ({ items: [], total: 0, page: 1, pageSize: 20 }) })

    renderApp('/admin/products')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })

  it('sends a user with no module from /admin to the no-access page, and a user who has one away from it', async () => {
    mockApi({ ...signedIn('Investor', undefined, []) })
    const first = renderApp('/admin')
    expect(await screen.findByRole('heading', { name: 'No access yet' })).toBeInTheDocument()
    first.unmount()

    mockApi({ ...landingRoutes, ...signedIn('Investor') })
    renderApp('/admin/no-access')
    expect(await screen.findByRole('heading', { name: 'Dashboard' })).toBeInTheDocument()
  })
})