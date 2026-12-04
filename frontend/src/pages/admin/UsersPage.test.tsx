import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { UserSummary } from '../../api/types'
import { signedIn } from '../../test/auth'
import { jsonResponse, mockApi } from '../../test/mockApi'
import type { MockRequest } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const USERS = 'GET /api/admin/users'

const owner: UserSummary = { id: 'u0', email: 'owner@test.local', fullName: 'Olivia Owner', roles: ['Owner'] }

async function fillForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Full name'), 'Sam Staff')
  await user.type(screen.getByLabelText('Email'), 'sam@test.local')
  await user.type(screen.getByLabelText('Password'), 'Str0ng!pass')
}

describe('UsersPage', () => {
  it('lists users with their roles', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner, { ...owner, id: 'u1', email: 'inv@test.local', fullName: 'Ivy Investor', roles: ['Investor'] }] })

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
        const input = request.body as { email: string; fullName: string; role: 'Staff' | 'Investor' }
        const created: UserSummary = { id: 'u9', email: input.email, fullName: input.fullName, roles: [input.role] }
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
      email: 'sam@test.local',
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
      'POST /api/admin/users': () => ({ id: 'u9', email: 'x', fullName: 'x', roles: ['Investor'] }),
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
          errors: { email: ['Email is already taken.'], password: ['Passwords must be at least 8 characters.'] },
        }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByText('Email is already taken.')).toBeInTheDocument()
    expect(screen.getByText('Passwords must be at least 8 characters.')).toBeInTheDocument()
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
