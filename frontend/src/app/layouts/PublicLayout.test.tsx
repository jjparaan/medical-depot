import { render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import { AppProviders } from '../AppProviders'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { PublicLayout } from './PublicLayout'

function renderLayout() {
  return render(
    <AppProviders>
      <MemoryRouter initialEntries={['/']}>
        <Routes>
          <Route element={<PublicLayout />}>
            <Route index element={<p>Shop page</p>} />
          </Route>
        </Routes>
      </MemoryRouter>
    </AppProviders>,
  )
}

const mainNav = () => screen.getByRole('navigation', { name: 'Main' })

describe('public layout sign-in link', () => {
  it('offers "Sign in" to a visitor who is not signed in', async () => {
    mockApi({})

    renderLayout()

    const link = within(mainNav()).getByRole('link', { name: 'Sign in' })
    expect(link).toHaveAttribute('href', '/admin')
    expect(within(mainNav()).queryByRole('link', { name: 'Back to admin' })).not.toBeInTheDocument()
  })

  it.each(['SuperAdmin', 'Owner', 'Staff', 'Investor'] as const)('says "Back to admin" and still goes to /admin when a %s is signed in', async (role) => {
    mockApi({ ...signedIn(role) })

    renderLayout()

    const link = await within(mainNav()).findByRole('link', { name: 'Back to admin' })
    expect(link).toHaveAttribute('href', '/admin')
    expect(within(mainNav()).queryByRole('link', { name: 'Sign in' })).not.toBeInTheDocument()
  })

  it('shows neither label while the session is still being checked', async () => {
    localStorage.setItem('md.token', 'test-token')
    vi.spyOn(globalThis, 'fetch').mockImplementation(() => new Promise<Response>(() => {})) // /auth/me never answers

    renderLayout()

    expect(within(mainNav()).getByRole('link', { name: 'Products' })).toBeInTheDocument()
    expect(within(mainNav()).queryByRole('link', { name: 'Sign in' })).not.toBeInTheDocument()
    expect(within(mainNav()).queryByRole('link', { name: 'Back to admin' })).not.toBeInTheDocument()
    expect(within(mainNav()).getAllByRole('link')).toHaveLength(2)
  })

  it('falls back to "Sign in" when the stored session turns out to be expired', async () => {
    localStorage.setItem('md.token', 'old')
    mockApi({ 'GET /api/auth/me': () => jsonResponse(401, {}) })

    renderLayout()

    expect(await within(mainNav()).findByRole('link', { name: 'Sign in' })).toBeInTheDocument()
    await waitFor(() => expect(localStorage.getItem('md.token')).toBeNull())
    expect(within(mainNav()).queryByRole('link', { name: 'Back to admin' })).not.toBeInTheDocument()
  })
})
