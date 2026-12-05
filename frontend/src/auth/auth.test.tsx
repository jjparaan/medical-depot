import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { AppProviders } from '../AppProviders'
import { signedIn } from '../test/auth'
import { jsonResponse, mockApi } from '../test/mockApi'
import { renderApp } from '../test/render'
import { ProtectedRoute } from './ProtectedRoute'

describe('sign in', () => {
  it('signs in, stores the token and lands on the admin home', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        email: 'staff@test.local',
        fullName: 'Sam Staff',
        roles: ['Staff'],
      }),
    })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Email'), 'staff@test.local')
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Welcome, Sam Staff')).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBe('jwt-123')
    expect(api.calls[0].body).toEqual({ email: 'staff@test.local', password: 'Passw0rd!x' })
  })

  async function signInAfterBeingSentAwayFrom(path: string, role: 'Owner' | 'Staff' | 'Investor') {
    const user = userEvent.setup()
    mockApi({
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        email: `${role.toLowerCase()}@test.local`,
        fullName: `Test ${role}`,
        roles: [role],
      }),
      'GET /api/admin/users': () => [],
      'GET /api/admin/products': () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
      'GET /api/admin/categories': () => [],
    })
    renderApp(path) // anonymous, so the protected route redirects to the login page and remembers the target
    await user.type(await screen.findByLabelText('Email'), `${role.toLowerCase()}@test.local`)
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))
  }

  it('returns to the page the visitor was sent away from when their role may open it', async () => {
    await signInAfterBeingSentAwayFrom('/admin/users', 'Owner')

    expect(await screen.findByRole('heading', { name: 'Users' })).toBeInTheDocument()
  })

  it('falls back to the admin home when their role may not open the page they were sent away from', async () => {
    await signInAfterBeingSentAwayFrom('/admin/users', 'Investor')

    expect(await screen.findByText('Welcome, Test Investor')).toBeInTheDocument()
    expect(screen.queryByText(/access denied/i)).not.toBeInTheDocument()
  })

  it('tells the visitor to wait when sign-in is rate limited', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(429, {}) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Email'), 'staff@test.local')
    await user.type(screen.getByLabelText('Password'), 'whatever')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/too many sign-in attempts/i)
  })

  it('shows an error for wrong credentials and stores nothing', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(401, { title: 'Invalid email or password.' }) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Email'), 'staff@test.local')
    await user.type(screen.getByLabelText('Password'), 'wrong')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.')
    expect(localStorage.getItem('md.token')).toBeNull()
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
    mockApi({ ...signedIn('Staff', 'Sam Staff') })
    renderApp('/admin')

    expect(await screen.findByText('Welcome, Sam Staff')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('refuses roles that are not allowed on a protected route', async () => {
    mockApi({ ...signedIn('Staff') })

    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/secret']}>
          <Routes>
            <Route element={<ProtectedRoute roles={['Owner']} />}>
              <Route path="/secret" element={<p>Owner secret</p>} />
            </Route>
          </Routes>
        </MemoryRouter>
      </AppProviders>,
    )

    expect(await screen.findByText(/don.t have access/i)).toBeInTheDocument()
    expect(screen.queryByText('Owner secret')).not.toBeInTheDocument()
  })
})

describe('admin navigation', () => {
  const linksFor = async (role: 'Owner' | 'Staff' | 'Investor') => {
    mockApi({ ...signedIn(role) })
    renderApp('/admin')
    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    return (name: string) => within(nav).queryByRole('link', { name })
  }

  it('shows everything to the owner', async () => {
    const link = await linksFor('Owner')
    for (const name of ['Dashboard', 'Products', 'Inquiries', 'Users']) expect(link(name)).toBeInTheDocument()
  })

  it('shows products and inquiries to staff only', async () => {
    const link = await linksFor('Staff')
    expect(link('Products')).toBeInTheDocument()
    expect(link('Inquiries')).toBeInTheDocument()
    expect(link('Dashboard')).not.toBeInTheDocument()
    expect(link('Users')).not.toBeInTheDocument()
  })

  it('shows the dashboard to investors only', async () => {
    const link = await linksFor('Investor')
    expect(link('Dashboard')).toBeInTheDocument()
    expect(link('Products')).not.toBeInTheDocument()
    expect(link('Inquiries')).not.toBeInTheDocument()
  })
})
