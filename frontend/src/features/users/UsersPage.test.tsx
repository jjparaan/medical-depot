import { render, screen, waitFor, within } from '@testing-library/react'
import { useQueryClient } from '@tanstack/react-query'
import type { QueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { User } from './types'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { AppProviders } from '@/app/AppProviders'
import { renderApp } from '@/shared/test/render'
import { UsersPage } from './UsersPage'

const USERS = 'GET /api/admin/users'

const owner: User = { id: 'u0', username: 'owner', fullName: 'Olivia Owner', roles: ['Owner'], isActive: true, canManage: false }

async function fillForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Full name'), 'Sam Staff')
  await user.type(screen.getByLabelText('Username'), 'sam')
  await user.type(screen.getByLabelText('Password'), 'Str0ng!pass')
}

function CaptureClient({ onClient }: { onClient: (client: QueryClient) => void }) {
  const client = useQueryClient()
  useEffect(() => {
    onClient(client)
  }, [client, onClient])
  return null
}

describe('UsersPage', () => {
  it('does not keep the new password in react-query state after a successful create', async () => {
    const user = userEvent.setup()
    let client: QueryClient | undefined
    mockApi({
      [USERS]: () => [owner],
      'POST /api/admin/users': () => ({ id: 'u9', username: 'sam', fullName: 'Sam Staff', roles: ['Staff'], isActive: true, canManage: true }),
    })
    render(
      <AppProviders>
        <UsersPage />
        <CaptureClient onClient={(c) => (client = c)} />
      </AppProviders>,
    )

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))
    expect(await screen.findByText('User added.')).toBeInTheDocument()

    await waitFor(() => {
      const remembered = client!.getMutationCache().getAll().map((m) => JSON.stringify(m.state.variables ?? null))
      expect(remembered.join('')).not.toContain('Str0ng!pass')
    })
  })

  it('lists users with their roles', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner, { ...owner, id: 'u1', username: 'ivy', fullName: 'Ivy Investor', roles: ['Investor'], canManage: true }] })

    renderApp('/admin/users')

    const list = await screen.findByRole('list', { name: 'Users' })
    const [first, second] = within(list).getAllByRole('listitem')
    expect(first).toHaveTextContent('Olivia Owner')
    expect(first).toHaveTextContent('Owner')
    expect(second).toHaveTextContent('Ivy Investor')
    expect(second).toHaveTextContent('Investor')
  })

  it('creates a staff user and refreshes the list', async () => {
    const user = userEvent.setup()
    const users = [owner]
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => users,
      'POST /api/admin/users': (request: MockRequest) => {
        const input = request.body as { username: string; fullName: string; role: 'Staff' | 'Investor' }
        const created: User = { id: 'u9', username: input.username, fullName: input.fullName, roles: [input.role], isActive: true, canManage: true }
        users.push(created)
        return created
      },
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByText('User added.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByText('Sam Staff')).toBeInTheDocument())
    expect(api.callsTo('POST /api/admin/users')[0].body).toEqual({
      username: 'sam',
      fullName: 'Sam Staff',
      password: 'Str0ng!pass',
      role: 'Staff',
    })
    expect(screen.getByLabelText('Password')).toHaveValue('')
  })

  it('can create an investor', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => ({ id: 'u9', username: 'x', fullName: 'x', roles: ['Investor'], isActive: true, canManage: true }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Investor')
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/users')).toHaveLength(1))
    expect(api.callsTo('POST /api/admin/users')[0].body).toMatchObject({ role: 'Investor' })
  })

  it('shows server validation errors under the fields', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () =>
        jsonResponse(400, {
          title: 'Invalid',
          errors: { username: ['Username is already taken.'], password: ['Passwords must be at least 8 characters.'] },
        }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByText('Username is already taken.')).toBeInTheDocument()
    expect(screen.getByText('Passwords must be at least 8 characters.')).toBeInTheDocument()
  })

  it('links each server error to its own input', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => jsonResponse(400, { errors: { username: ['Username is already taken.'] } }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    const username = await screen.findByLabelText('Username')
    await waitFor(() => expect(username).toBeInvalid())
    expect(username).toHaveAccessibleDescription('Username is already taken.')
    expect(screen.getByLabelText('Password')).not.toBeInvalid()
    expect(screen.getByLabelText('Full name')).not.toBeInvalid()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('links a password policy error to the password input', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () =>
        jsonResponse(400, { errors: { password: ['Passwords must have at least one digit.'] } }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    const password = screen.getByLabelText('Password')
    await waitFor(() => expect(password).toBeInvalid())
    expect(password).toHaveAccessibleDescription('Passwords must have at least one digit.')
    expect(screen.getByLabelText('Username')).not.toBeInvalid()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows an alert for a 400 with unrecognised error keys', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => jsonResponse(400, { title: 'Invalid', errors: { '$.role': ['bad'] } }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('bad')
    expect(screen.queryByText('User added.')).not.toBeInTheDocument()
  })

  it('shows an alert for a 400 with an empty errors map', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => jsonResponse(400, { title: 'One or more validation errors occurred.', errors: {} }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('One or more validation errors occurred.')
  })

  it('shows an alert for a 400 with no body', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => new Response('not json', { status: 400 }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
  })

  it('shows an alert for a server error', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => jsonResponse(500, { title: 'Boom' }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Boom')
  })

  it('shows an alert when the network fails, and clears it on the next submit', async () => {
    const user = userEvent.setup()
    let fail = true
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => {
        if (fail) throw new TypeError('Failed to fetch')
        return { id: 'u9', username: 'sam', fullName: 'Sam Staff', roles: ['Staff'], isActive: true, canManage: true }
      },
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not add the user.')

    fail = false
    await user.click(screen.getByRole('button', { name: 'Add user' }))
    expect(await screen.findByText('User added.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('disables the button while saving and sends only one request', async () => {
    const user = userEvent.setup()
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => {
      release = resolve
    })
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => ({ id: 'u9', username: 'sam', fullName: 'Sam Staff', roles: ['Staff'], isActive: true, canManage: true }),
    })
    // mockApi handlers are synchronous, so hold the POST open by wrapping the mocked fetch.
    const mockedFetch = vi.mocked(globalThis.fetch)
    const inner = mockedFetch.getMockImplementation()!
    mockedFetch.mockImplementation(async (input, init) => {
      if (init?.method === 'POST') await gate
      return inner(input, init)
    })
    const postsSent = () => mockedFetch.mock.calls.filter(([, init]) => init?.method === 'POST').length
    renderApp('/admin/users')

    await fillForm(user)
    const button = screen.getByRole('button', { name: 'Add user' })
    await user.click(button)

    await waitFor(() => expect(button).toBeDisabled())
    await user.click(button)
    expect(postsSent()).toBe(1)

    release()
    expect(await screen.findByText('User added.')).toBeInTheDocument()
    expect(api.callsTo('POST /api/admin/users')).toHaveLength(1)
    await waitFor(() => expect(button).toBeEnabled())
  })

  it('offers only the Staff and Investor roles', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner] })
    renderApp('/admin/users')

    const role = await screen.findByLabelText('Role')
    expect(within(role).getAllByRole('option').map((option) => option.textContent)).toEqual(['Staff', 'Investor'])
  })

  it('uses a password field that is not autofilled', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner] })
    renderApp('/admin/users')

    const password = await screen.findByLabelText('Password')
    expect(password).toHaveAttribute('type', 'password')
    expect(password).toHaveAttribute('autocomplete', 'new-password')
  })

  it('is closed to investors', async () => {
    mockApi({ ...signedIn('Investor') })

    renderApp('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
