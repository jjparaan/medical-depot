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
const CREATE = 'POST /api/admin/users'
const ROLES = 'GET /api/admin/users/roles'

const owner: User = {
  id: 'u0',
  username: 'owner',
  fullName: 'Olivia Owner',
  roles: ['Owner'],
  isActive: true,
  canManage: false,
  isLocked: false,
  canUnlock: false,
}
const created = (overrides: Partial<User> = {}): User => ({
  id: 'u9',
  username: 'sam',
  fullName: 'Sam Staff',
  roles: ['Staff'],
  isActive: true,
  canManage: true,
  isLocked: false,
  canUnlock: false,
  ...overrides,
})

type Typist = ReturnType<typeof userEvent.setup>

/** Opens the Add user dialog from the page button. */
async function openAdd(user: Typist) {
  await user.click(await screen.findByRole('button', { name: 'Add user' }))
  return screen.findByRole('dialog', { name: 'Add a user' })
}

async function fillForm(user: Typist, dialog: HTMLElement) {
  await user.type(within(dialog).getByLabelText('Full name'), 'Sam Staff')
  await user.type(within(dialog).getByLabelText('Username'), 'sam')
  await user.type(within(dialog).getByLabelText('Password'), 'Str0ng!pass')
}

const submit = (user: Typist, dialog: HTMLElement) => user.click(within(dialog).getByRole('button', { name: 'Add user' }))

/** Opens the dialog, fills it and submits. */
async function addSam(user: Typist) {
  const dialog = await openAdd(user)
  await fillForm(user, dialog)
  await submit(user, dialog)
  return dialog
}

function CaptureClient({ onClient }: { onClient: (client: QueryClient) => void }) {
  const client = useQueryClient()
  useEffect(() => {
    onClient(client)
  }, [client, onClient])
  return null
}

describe('UsersPage', () => {
  it('shows the accounts in a table: name, username, role, status', async () => {
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner, created({ id: 'u1', username: 'ivy', fullName: 'Ivy Investor', roles: ['Investor'] })],
    })

    renderApp('/admin/users')

    const table = await screen.findByRole('table', { name: 'Users' })
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Name', 'Username', 'Role', 'Status', 'Actions'])
    const [, first, second] = within(table).getAllByRole('row')
    expect(within(first).getByRole('rowheader')).toHaveTextContent('Olivia Owner')
    expect(first).toHaveTextContent('owner')
    expect(first).toHaveTextContent('Owner')
    expect(first).toHaveTextContent('Active')
    expect(within(second).getByRole('rowheader')).toHaveTextContent('Ivy Investor')
    expect(second).toHaveTextContent('Investor')
  })

  it('has no form on the page: adding a user starts from a button', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner] })

    renderApp('/admin/users')

    expect(await screen.findByRole('button', { name: 'Add user' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Username')).not.toBeInTheDocument()
  })

  it('opens the dialog with an empty form and returns focus to the button on Cancel', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'] })
    renderApp('/admin/users')

    const button = await screen.findByRole('button', { name: 'Add user' })
    await user.click(button)
    const dialog = await screen.findByRole('dialog', { name: 'Add a user' })

    expect(within(dialog).getByLabelText('Full name')).toHaveValue('')
    await waitFor(() => expect(within(dialog).getByLabelText('Role')).toHaveValue('Staff'))
    expect(dialog).toContainElement(document.activeElement as HTMLElement)

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(button).toHaveFocus()
  })

  it('does not keep the new password in react-query state after a successful create', async () => {
    const user = userEvent.setup()
    let client: QueryClient | undefined
    mockApi({ [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'], [CREATE]: () => created() })
    render(
      <AppProviders>
        <UsersPage />
        <CaptureClient onClient={(c) => (client = c)} />
      </AppProviders>,
    )

    await addSam(user)
    expect(await screen.findByText('User added.')).toBeInTheDocument()

    await waitFor(() => {
      const remembered = client!.getMutationCache().getAll().map((m) => JSON.stringify(m.state.variables ?? null))
      expect(remembered.join('')).not.toContain('Str0ng!pass')
    })
  })

  it('creates a staff user, closes the dialog, refreshes the list and starts the next form empty', async () => {
    const user = userEvent.setup()
    const users = [owner]
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => users,
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: (request: MockRequest) => {
        const input = request.body as { username: string; fullName: string; role: 'Staff' | 'Investor' }
        const added = created({ username: input.username, fullName: input.fullName, roles: [input.role] })
        users.push(added)
        return added
      },
    })
    renderApp('/admin/users')

    await addSam(user)

    expect(await screen.findByText('User added.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => expect(screen.getByText('Sam Staff')).toBeInTheDocument())
    expect(api.callsTo(CREATE)[0].body).toEqual({ username: 'sam', fullName: 'Sam Staff', password: 'Str0ng!pass', role: 'Staff' })

    const again = await openAdd(user)
    expect(within(again).getByLabelText('Password')).toHaveValue('')
    expect(within(again).getByLabelText('Full name')).toHaveValue('')
    expect(screen.queryByText('User added.')).not.toBeInTheDocument()
  })

  it('can create an investor', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'], [CREATE]: () => created({ roles: ['Investor'] }) })
    renderApp('/admin/users')

    const dialog = await openAdd(user)
    await fillForm(user, dialog)
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'Investor')
    await submit(user, dialog)

    await waitFor(() => expect(api.callsTo(CREATE)).toHaveLength(1))
    expect(api.callsTo(CREATE)[0].body).toMatchObject({ role: 'Investor' })
  })

  it('shows server validation errors under the fields and keeps the dialog open', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () =>
        jsonResponse(400, {
          title: 'Invalid',
          errors: { username: ['Username is already taken.'], password: ['Passwords must be at least 8 characters.'] },
        }),
    })
    renderApp('/admin/users')

    await addSam(user)

    expect(await screen.findByText('Username is already taken.')).toBeInTheDocument()
    expect(screen.getByText('Passwords must be at least 8 characters.')).toBeInTheDocument()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(screen.queryByText('User added.')).not.toBeInTheDocument()
  })

  it('links each server error to its own input', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => jsonResponse(400, { errors: { username: ['Username is already taken.'] } }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    const username = within(dialog).getByLabelText('Username')
    await waitFor(() => expect(username).toBeInvalid())
    expect(username).toHaveAccessibleDescription('Username is already taken.')
    expect(within(dialog).getByLabelText('Password')).not.toBeInvalid()
    expect(within(dialog).getByLabelText('Full name')).not.toBeInvalid()
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('links a password policy error to the password input', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => jsonResponse(400, { errors: { password: ['Passwords must have at least one digit.'] } }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    const password = within(dialog).getByLabelText('Password')
    await waitFor(() => expect(password).toBeInvalid())
    expect(password).toHaveAccessibleDescription('Passwords must have at least one digit.')
    expect(within(dialog).getByLabelText('Username')).not.toBeInvalid()
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows an alert for a 400 with unrecognised error keys', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => jsonResponse(400, { title: 'Invalid', errors: { '$.role': ['bad'] } }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('bad')
    expect(screen.queryByText('User added.')).not.toBeInTheDocument()
  })

  it('shows an alert for a 400 with an empty errors map', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => jsonResponse(400, { title: 'One or more validation errors occurred.', errors: {} }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('One or more validation errors occurred.')
  })

  it('shows an alert for a 400 with no body', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => new Response('not json', { status: 400 }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    expect(await within(dialog).findByRole('alert')).toBeInTheDocument()
  })

  it('shows an alert for a server error', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => jsonResponse(500, { title: 'Boom' }),
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Boom')
  })

  it('shows an alert when the network fails, and clears it on the next submit', async () => {
    const user = userEvent.setup()
    let fail = true
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor'],
      [CREATE]: () => {
        if (fail) throw new TypeError('Failed to fetch')
        return created()
      },
    })
    renderApp('/admin/users')

    const dialog = await addSam(user)
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Could not add the user.')

    fail = false
    await submit(user, dialog)
    expect(await screen.findByText('User added.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('disables the buttons while saving and sends only one request', async () => {
    const user = userEvent.setup()
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => {
      release = resolve
    })
    const api = mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'], [CREATE]: () => created() })
    // mockApi handlers are synchronous, so hold the POST open by wrapping the mocked fetch.
    const mockedFetch = vi.mocked(globalThis.fetch)
    const inner = mockedFetch.getMockImplementation()!
    mockedFetch.mockImplementation(async (input, init) => {
      if (init?.method === 'POST') await gate
      return inner(input, init)
    })
    const postsSent = () => mockedFetch.mock.calls.filter(([, init]) => init?.method === 'POST').length
    renderApp('/admin/users')

    const dialog = await openAdd(user)
    await fillForm(user, dialog)
    const button = within(dialog).getByRole('button', { name: 'Add user' })
    await user.click(button)

    await waitFor(() => expect(button).toBeDisabled())
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled()
    await user.click(button)
    expect(postsSent()).toBe(1)

    release()
    expect(await screen.findByText('User added.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)).toHaveLength(1)
  })

  it('offers only the Staff and Investor roles', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'] })
    renderApp('/admin/users')

    const dialog = await openAdd(user)

    await waitFor(() =>
      expect(within(within(dialog).getByLabelText('Role')).getAllByRole('option').map((option) => option.textContent)).toEqual(['Staff', 'Investor']),
    )
  })

  it('offers the roles the server lists, custom ones included, and sends the chosen one', async () => {
    const user = userEvent.setup()
    const calls = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor', 'Cashier'],
      [CREATE]: () => created({ roles: ['Cashier'] }),
    })
    renderApp('/admin/users')

    const dialog = await openAdd(user)
    await waitFor(() => expect(within(dialog).getByRole('option', { name: 'Cashier' })).toBeInTheDocument())
    expect(within(dialog).getAllByRole('option').map((o) => o.textContent)).toEqual(['Staff', 'Investor', 'Cashier'])
    await fillForm(user, dialog)
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'Cashier')
    await submit(user, dialog)

    await waitFor(() => expect(calls.callsTo(CREATE)).toHaveLength(1))
    expect(calls.callsTo(CREATE)[0].body).toMatchObject({ role: 'Cashier' })
  })

  it('cannot be submitted until the role list has loaded, and says when it could not load', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => jsonResponse(500, { title: 'boom' }) })
    renderApp('/admin/users')

    const dialog = await openAdd(user)

    expect(await within(dialog).findByText('Could not load the roles.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Add user' })).toBeDisabled()
  })

  it('uses a password field that is not autofilled', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => ['Staff', 'Investor'] })
    renderApp('/admin/users')

    const dialog = await openAdd(user)

    const password = within(dialog).getByLabelText('Password')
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
