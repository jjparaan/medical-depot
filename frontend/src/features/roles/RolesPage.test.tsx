import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { PermissionKey } from '@/features/auth'
import type { RoleUpdate, RolesMatrix } from './types'
import { signedIn } from '@/shared/test/auth'
import { customRole, rolesMatrix } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const ROLES = 'GET /api/admin/roles'
const SAVE = 'PUT /api/admin/roles'

/** jsdom has no media queries: say how wide the viewport is, and every `(min-width: Npx)` query answers accordingly. */
function stubViewport(width: number) {
  Object.defineProperty(window, 'matchMedia', {
    configurable: true,
    writable: true,
    value: (query: string) => ({
      matches: width >= Number(/min-width:\s*(\d+)px/.exec(query)?.[1] ?? 0),
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
    }),
  })
}

afterEach(() => {
  delete (window as { matchMedia?: unknown }).matchMedia
})

/** An in-memory API: GET returns the matrix, PUT replaces the sent roles' grants and returns the matrix. */
function rolesServer(initial: RolesMatrix = rolesMatrix()) {
  const matrix: RolesMatrix = structuredClone(initial)
  return {
    matrix,
    routes: {
      ...signedIn('SuperAdmin'),
      [ROLES]: () => matrix,
      [SAVE]: (request: MockRequest) => {
        for (const item of (request.body as { roles: RoleUpdate[] }).roles)
          matrix.roles.find((r) => r.name === item.name)!.permissions = item.permissions
        return matrix
      },
    },
  }
}

const box = (role: string, module: string) => screen.getByRole('checkbox', { name: `${role} can access ${module}` })
/** The row header of a role in the wide table (the role name comes first, so a name prefix finds it). */
const roleHeader = (role: string) => screen.getByRole('rowheader', { name: new RegExp(`^${role}`) })
const save = () => screen.getByRole('button', { name: 'Save' })
const discard = () => screen.getByRole('button', { name: 'Discard' })

async function openPage() {
  renderApp('/admin/roles')
  await screen.findByRole('table', { name: 'Role access matrix' })
}

describe('RolesPage matrix', () => {
  it('shows the heading, the helper text and one checkbox per role and module', async () => {
    mockApi(rolesServer().routes)

    await openPage()

    expect(screen.getByRole('heading', { name: 'Roles' })).toBeInTheDocument()
    expect(
      screen.getByText(
        'Choose which modules each role can open. Changes apply immediately. SuperAdmin always has full access and cannot be changed.',
      ),
    ).toBeInTheDocument()
    const table = screen.getByRole('table', { name: 'Role access matrix' })
    const headers = within(table).getAllByRole('columnheader').map((h) => h.textContent ?? '')
    expect(headers[0]).toBe('Role')
    expect(headers.slice(1)).toEqual([
      'DashboardStock and inquiry summary figures.',
      'ProductsProducts, categories and stock movements.',
      'InquiriesCustomer inquiries and their status.',
      'ReportsInquiry demand and stock reports.',
      'UsersStaff and investor accounts.',
      'System ConfigSystem settings that tune the shop.SuperAdmin only',
      'RolesWhich modules each role can open.SuperAdmin only',
    ])
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows.map((row) => within(row).getByRole('rowheader').querySelector('.roles-role-name')?.textContent)).toEqual([
      'SuperAdmin',
      'Owner',
      'Staff',
      'Investor',
    ])
    for (const row of rows) expect(within(row).getAllByRole('checkbox')).toHaveLength(7)
    expect(within(table).getAllByRole('checkbox')).toHaveLength(28)
  })

  it('ticks the default grants of each role', async () => {
    mockApi(rolesServer().routes)

    await openPage()

    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users']) expect(box('Owner', module)).toBeChecked()
    for (const module of ['System Config', 'Roles']) expect(box('Owner', module)).not.toBeChecked()
    expect(box('Staff', 'Products')).toBeChecked()
    expect(box('Staff', 'Inquiries')).toBeChecked()
    expect(box('Staff', 'Dashboard')).not.toBeChecked()
    expect(box('Investor', 'Dashboard')).toBeChecked()
    expect(box('Investor', 'Reports')).toBeChecked()
    expect(box('Investor', 'Products')).not.toBeChecked()
  })

  it('shows how many users each role has', async () => {
    mockApi(rolesServer().routes)

    await openPage()

    expect(roleHeader('Staff')).toHaveTextContent('3 users')
    expect(roleHeader('Owner')).toHaveTextContent('1 user')
    expect(roleHeader('Owner')).not.toHaveTextContent('1 users')
  })

  it('shows the SuperAdmin row checked, disabled and marked Locked in text', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()

    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users', 'System Config', 'Roles']) {
      expect(box('SuperAdmin', module)).toBeChecked()
      expect(box('SuperAdmin', module)).toBeDisabled()
    }
    expect(within(roleHeader('SuperAdmin')).getByText('Locked')).toBeVisible()
    expect(screen.getAllByText('Locked')).toHaveLength(1)

    await user.click(box('SuperAdmin', 'Roles'))
    expect(box('SuperAdmin', 'Roles')).toBeChecked()
    expect(save()).toBeDisabled()
    expect(api.callsTo(SAVE)).toHaveLength(0)
  })

  it('keeps Save and Discard disabled until something changes', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()

    expect(save()).toBeDisabled()
    expect(discard()).toBeDisabled()

    await user.click(box('Staff', 'Users'))
    expect(save()).toBeEnabled()
    expect(discard()).toBeEnabled()

    await user.click(box('Staff', 'Users')) // back to what is stored
    expect(save()).toBeDisabled()
  })

  it('marks changed cells and roles with text, not only colour, and clears the marks when an edit is undone', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()
    const staffHeader = () => roleHeader('Staff')

    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
    expect(screen.queryByText('Modified')).not.toBeInTheDocument()

    await user.click(box('Staff', 'Users'))
    await user.click(box('Staff', 'Products'))

    expect(screen.getAllByText('Changed')).toHaveLength(2)
    expect(within(staffHeader()).getByText('Modified')).toBeInTheDocument()
    expect(within(roleHeader('Owner')).queryByText('Modified')).not.toBeInTheDocument()

    await user.click(box('Staff', 'Users'))
    await user.click(box('Staff', 'Products'))

    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
    expect(within(staffHeader()).queryByText('Modified')).not.toBeInTheDocument()
  })

  it('sends one PUT with only the changed roles when two cells are edited, then says how many were saved', async () => {
    const user = userEvent.setup()
    const server = rolesServer()
    const api = mockApi(server.routes)
    await openPage()

    await user.click(box('Staff', 'Users'))
    await user.click(box('Investor', 'Inquiries'))
    await user.click(save())

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 2 roles.')
    expect(api.callsTo(SAVE)).toHaveLength(1)
    expect(api.callsTo(SAVE)[0].body).toEqual({
      roles: [
        { name: 'Staff', permissions: ['products', 'inquiries', 'users'] },
        { name: 'Investor', permissions: ['dashboard', 'inquiries', 'reports'] },
      ],
    })
    expect(box('Staff', 'Users')).toBeChecked()
    expect(save()).toBeDisabled()
    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
  })

  it('sends the permissions in registry order whatever order the boxes were ticked in', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()

    await user.click(box('Investor', 'Inquiries'))
    await user.click(box('Investor', 'Products'))
    await user.click(save())

    await screen.findByRole('status')
    expect((api.callsTo(SAVE)[0].body as { roles: RoleUpdate[] }).roles).toEqual([
      { name: 'Investor', permissions: ['dashboard', 'products', 'inquiries', 'reports'] },
    ])
  })

  it('says "Saved 1 role." for one role and can save a role that was emptied', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()

    await user.click(box('Investor', 'Dashboard'))
    await user.click(box('Investor', 'Reports'))
    await user.click(save())

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)[0].body).toEqual({ roles: [{ name: 'Investor', permissions: [] }] })
    expect(box('Investor', 'Dashboard')).not.toBeChecked()
  })

  it('saves when Enter is pressed on a checkbox, and sends nothing when nothing changed', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()

    box('Staff', 'Users').focus()
    await user.keyboard('{Enter}')
    expect(api.callsTo(SAVE)).toHaveLength(0)

    await user.keyboard(' ') // Space ticks the focused checkbox
    expect(box('Staff', 'Users')).toBeChecked()
    await user.keyboard('{Enter}')

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)).toHaveLength(1)
  })

  it('Discard puts every edit back', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()
    await user.click(box('Staff', 'Users'))
    await user.click(box('Owner', 'Dashboard'))

    await user.click(discard())

    expect(box('Staff', 'Users')).not.toBeChecked()
    expect(box('Owner', 'Dashboard')).toBeChecked()
    expect(save()).toBeDisabled()
    expect(api.callsTo(SAVE)).toHaveLength(0)
  })

  it('disables the buttons and sends a single request while a save is in flight', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    const original = vi.mocked(fetch).getMockImplementation()!
    let finish: () => void = () => {}
    vi.mocked(fetch).mockImplementation(async (input, init) => {
      if (init?.method === 'PUT') await new Promise<void>((resolve) => (finish = resolve))
      return original(input, init)
    })
    await openPage()
    await user.click(box('Staff', 'Users'))

    await user.click(save())
    await waitFor(() => expect(save()).toBeDisabled())
    expect(discard()).toBeDisabled()
    await user.click(box('Staff', 'Dashboard')) // ignored while saving
    expect(box('Staff', 'Dashboard')).not.toBeChecked()
    finish()

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)).toHaveLength(1)
  })

  describe('server errors', () => {
    it('shows an error naming the right role, using the index of the roles that were sent', async () => {
      const user = userEvent.setup()
      const server = rolesServer()
      mockApi({
        ...server.routes,
        [SAVE]: () => jsonResponse(400, { errors: { 'roles[1].permissions': ["Unknown permission 'x'."] } }),
      })
      await openPage()
      await user.click(box('Staff', 'Users')) // sent as roles[0]
      await user.click(box('Investor', 'Inquiries')) // sent as roles[1]

      await user.click(save())

      const errors = await screen.findByRole('list', { name: 'Role errors' })
      expect(errors).toHaveTextContent("Investor: Unknown permission 'x'.")
      expect(errors).not.toHaveTextContent('Staff')
      expect(box('Investor', 'Inquiries')).toHaveAttribute('aria-invalid', 'true')
      expect(box('Investor', 'Inquiries')).toHaveAccessibleDescription("Investor: Unknown permission 'x'.")
      expect(box('Staff', 'Users')).not.toHaveAttribute('aria-invalid')
      expect(screen.queryByRole('alert')).not.toBeInTheDocument() // every problem is shown next to its role
      expect(box('Staff', 'Users')).toBeChecked() // edits are kept for a retry
    })

    it('maps a role-name error to that role too, and clears it when that role is edited', async () => {
      const user = userEvent.setup()
      mockApi({
        ...rolesServer().routes,
        [SAVE]: () => jsonResponse(400, { errors: { 'roles[0].name': ['Role not found.'] } }),
      })
      await openPage()
      await user.click(box('Owner', 'Dashboard'))
      await user.click(save())
      expect(await screen.findByRole('list', { name: 'Role errors' })).toHaveTextContent('Owner: Role not found.')

      await user.click(box('Owner', 'Dashboard'))

      expect(screen.queryByRole('list', { name: 'Role errors' })).not.toBeInTheDocument()
    })

    it.each([
      ['an unmapped 400', () => jsonResponse(400, { errors: { roles: ['Provide at least one role to update.'] } }), /provide at least one role/i],
      ['a 400 with no errors', () => jsonResponse(400, {}), /could not save the roles/i],
      ['a server error', () => jsonResponse(500, { title: 'Boom' }), /could not save the roles/i],
      [
        'a network failure',
        () => {
          throw new TypeError('Failed to fetch')
        },
        /could not save the roles/i,
      ],
    ])('shows a form-level alert for %s and keeps the edits', async (_name, respond, message) => {
      const user = userEvent.setup()
      mockApi({ ...rolesServer().routes, [SAVE]: respond })
      await openPage()
      await user.click(box('Staff', 'Users'))

      await user.click(save())

      expect(await screen.findByRole('alert')).toHaveTextContent(message)
      expect(screen.queryByRole('status')).not.toBeInTheDocument()
      expect(box('Staff', 'Users')).toBeChecked()
      expect(save()).toBeEnabled()
    })

    it('clears the alert as soon as something is edited, and a retry can succeed', async () => {
      const user = userEvent.setup()
      let fail = true
      const server = rolesServer()
      mockApi({
        ...server.routes,
        [SAVE]: (request: MockRequest) => (fail ? jsonResponse(500, {}) : server.routes[SAVE](request)),
      })
      await openPage()
      await user.click(box('Staff', 'Users'))
      await user.click(save())
      await screen.findByRole('alert')

      fail = false
      await user.click(box('Staff', 'Dashboard'))
      expect(screen.queryByRole('alert')).not.toBeInTheDocument()
      await user.click(save())

      expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    })
  })

  describe('loading', () => {
    it('shows an alert when the roles cannot be loaded', async () => {
      mockApi({ ...signedIn('SuperAdmin'), [ROLES]: () => jsonResponse(500, {}) })

      renderApp('/admin/roles')

      expect(await screen.findByRole('alert')).toHaveTextContent('Could not load roles.')
      expect(screen.queryByRole('table')).not.toBeInTheDocument()
    })
  })

  describe('the signed-in user\'s own grants', () => {
    /**
     * A user who holds the Owner role and also reaches Roles through another role (SuperAdmin), with /auth/me answering from a
     * variable the test can change. The mock keeps 'roles' in the profile whatever Owner is saved with.
     */
    function ownerWithRoles() {
      let permissions: PermissionKey[] = ['dashboard', 'products', 'inquiries', 'reports', 'users', 'roles']
      const server = rolesServer()
      const api = mockApi({
        ...server.routes,
        'GET /api/auth/me': () => ({ id: 'u1', username: 'owner', fullName: 'Test Owner', roles: ['Owner'], permissions }),
        [SAVE]: (request: MockRequest) => {
          const sent = (request.body as { roles: RoleUpdate[] }).roles.find((r) => r.name === 'Owner')
          if (sent) permissions = [...sent.permissions, 'roles']
          return server.routes[SAVE](request)
        },
      })
      localStorage.setItem('md.token', 'test-token')
      return api
    }

    it('re-reads /api/auth/me after saving a change to a role the user holds, so the menu follows', async () => {
      const user = userEvent.setup()
      const api = ownerWithRoles()
      renderApp('/admin/roles')
      await screen.findByRole('table', { name: 'Role access matrix' })
      const nav = screen.getByRole('navigation', { name: 'Admin' })
      expect(within(nav).getByRole('link', { name: 'Users' })).toBeInTheDocument()
      expect(api.callsTo('GET /api/auth/me')).toHaveLength(1)

      await user.click(box('Owner', 'Users'))
      await user.click(save())

      await screen.findByRole('status')
      await waitFor(() => expect(api.callsTo('GET /api/auth/me')).toHaveLength(2))
      await waitFor(() => expect(within(nav).queryByRole('link', { name: 'Users' })).not.toBeInTheDocument())
      expect(within(nav).getByRole('link', { name: 'Roles' })).toBeInTheDocument()
    })

    it('does not re-read the profile when only another role changed', async () => {
      const user = userEvent.setup()
      const api = ownerWithRoles()
      renderApp('/admin/roles')
      await screen.findByRole('table', { name: 'Role access matrix' })

      await user.click(box('Staff', 'Users'))
      await user.click(save())

      await screen.findByRole('status')
      expect(api.callsTo('GET /api/auth/me')).toHaveLength(1)
    })
  })
})

describe('RolesPage SuperAdmin-only modules', () => {
  it('shows System Config and Roles disabled, unticked and marked "SuperAdmin only" for every other role', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()
    const table = screen.getByRole('table', { name: 'Role access matrix' })

    for (const role of ['Owner', 'Staff', 'Investor'])
      for (const module of ['System Config', 'Roles']) {
        expect(box(role, module)).toBeDisabled()
        expect(box(role, module)).not.toBeChecked()
        await user.click(box(role, module))
        expect(box(role, module)).not.toBeChecked()
      }
    // The cue is said once, in the column header, not in every cell.
    expect(within(table).getAllByText('SuperAdmin only')).toHaveLength(2)
    expect(box('Staff', 'Roles')).toHaveAttribute('title', 'SuperAdmin only')
    expect(save()).toBeDisabled()
    expect(api.callsTo(SAVE)).toHaveLength(0)
    // The other four modules stay editable, and the SuperAdmin row is locked rather than "SuperAdmin only".
    expect(box('Staff', 'Users')).toBeEnabled()
    expect(box('SuperAdmin', 'Roles')).toBeDisabled()
    expect(box('SuperAdmin', 'Roles')).toBeChecked()
  })

  it('shows "SuperAdmin only" in the System Config and Roles column headers and in no other', async () => {
    mockApi(rolesServer().routes)
    await openPage()
    const table = screen.getByRole('table', { name: 'Role access matrix' })

    for (const module of ['System Config', 'Roles'])
      expect(within(table).getByRole('columnheader', { name: new RegExp(`^${module}`) })).toHaveTextContent('SuperAdmin only')
    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users'])
      expect(within(table).getByRole('columnheader', { name: new RegExp(`^${module}`) })).not.toHaveTextContent('SuperAdmin only')
  })

  it('does the same in the cards, with the cue next to each reserved checkbox', async () => {
    stubViewport(320)
    mockApi(rolesServer().routes)
    renderApp('/admin/roles')
    const staff = await screen.findByRole('group', { name: /^Staff/ })

    for (const module of ['System Config', 'Roles']) {
      const checkbox = within(staff).getByRole('checkbox', { name: module })
      expect(checkbox).toBeDisabled()
      expect(checkbox).not.toBeChecked()
    }
    expect(within(staff).getAllByText('SuperAdmin only')).toHaveLength(2)
    expect(within(staff).getByRole('checkbox', { name: 'Users' })).toBeEnabled()
    expect(within(screen.getByRole('group', { name: /^SuperAdmin/ })).queryByText('SuperAdmin only')).not.toBeInTheDocument()
  })

  it('never shows a reserved module as ticked for another role, even if the server listed one', async () => {
    const server = rolesServer()
    server.matrix.roles.find((r) => r.name === 'Owner')!.permissions = ['dashboard', 'system_config']
    mockApi(server.routes)

    await openPage()

    expect(box('Owner', 'System Config')).not.toBeChecked()
    expect(box('Owner', 'Dashboard')).toBeChecked()
  })
})

describe('RolesPage when someone else saved first', () => {
  it('keeps the edits, says so, and refreshes the baseline so a retry does not blindly overwrite', async () => {
    const user = userEvent.setup()
    const server = rolesServer()
    let first = true
    const api = mockApi({
      ...server.routes,
      [SAVE]: (request: MockRequest) => {
        if (first) {
          first = false
          // The other administrator emptied Staff's Inquiries meanwhile.
          server.matrix.roles.find((r) => r.name === 'Staff')!.permissions = ['products']
          return jsonResponse(409, { title: 'These roles were changed by someone else. Reload and try again.' })
        }
        return server.routes[SAVE](request)
      },
    })
    await openPage()
    await user.click(box('Staff', 'Users'))

    await user.click(save())

    expect(await screen.findByRole('alert')).toHaveTextContent('Someone else changed roles. Review and save again.')
    await waitFor(() => expect(api.callsTo(ROLES)).toHaveLength(2)) // the matrix was fetched again
    expect(box('Staff', 'Users')).toBeChecked() // the edit is still on screen
    // Against the fresh baseline Staff's Inquiries box now differs too, so it is marked and the retry shows what it would restore.
    await waitFor(() => expect(screen.getAllByText('Changed')).toHaveLength(2))
    expect(box('Staff', 'Inquiries')).toBeChecked()
    expect(save()).toBeEnabled()

    await user.click(save())

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)).toHaveLength(2)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('RolesPage on a narrow screen', () => {
  it('shows one fieldset per role instead of the table', async () => {
    stubViewport(375)
    mockApi(rolesServer().routes)

    renderApp('/admin/roles')

    expect(await screen.findByRole('group', { name: /^SuperAdmin/ })).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
    const groups = screen.getAllByRole('group')
    expect(groups.map((g) => g.querySelector('legend .roles-role-name')?.textContent)).toEqual(['SuperAdmin', 'Owner', 'Staff', 'Investor'])
    const staff = screen.getByRole('group', { name: /^Staff/ })
    expect(staff).toHaveAccessibleName(expect.stringContaining('3 users'))
    expect(within(staff).getAllByRole('checkbox')).toHaveLength(7)
    expect(within(staff).getByRole('checkbox', { name: 'Products' })).toBeChecked()
    expect(within(staff).getByRole('checkbox', { name: 'Products' })).toHaveAccessibleDescription('Products, categories and stock movements.')
    expect(within(staff).getByRole('checkbox', { name: 'Users' })).not.toBeChecked()
  })

  it('locks the SuperAdmin card with a visible cue', async () => {
    stubViewport(320)
    mockApi(rolesServer().routes)
    renderApp('/admin/roles')

    const superAdmin = await screen.findByRole('group', { name: /^SuperAdmin/ })

    expect(within(superAdmin).getByText('Locked')).toBeVisible()
    for (const checkbox of within(superAdmin).getAllByRole('checkbox')) {
      expect(checkbox).toBeChecked()
      expect(checkbox).toBeDisabled()
    }
  })

  it('edits, marks the change, and saves one PUT with only the changed roles', async () => {
    stubViewport(375)
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    renderApp('/admin/roles')
    const staff = await screen.findByRole('group', { name: /^Staff/ })
    const investor = screen.getByRole('group', { name: /^Investor/ })

    await user.click(within(staff).getByRole('checkbox', { name: 'Users' }))
    await user.click(within(investor).getByRole('checkbox', { name: 'Inquiries' }))

    expect(within(staff).getByText('Modified')).toBeInTheDocument()
    expect(within(staff).getByText('Changed')).toBeInTheDocument()
    expect(within(screen.getByRole('group', { name: /^Owner/ })).queryByText('Modified')).not.toBeInTheDocument()

    await user.click(save())

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 2 roles.')
    expect(api.callsTo(SAVE)).toHaveLength(1)
    expect(api.callsTo(SAVE)[0].body).toEqual({
      roles: [
        { name: 'Staff', permissions: ['products', 'inquiries', 'users'] },
        { name: 'Investor', permissions: ['dashboard', 'inquiries', 'reports'] },
      ],
    })
  })

  it('shows a role error on the right card', async () => {
    stubViewport(375)
    const user = userEvent.setup()
    mockApi({
      ...rolesServer().routes,
      [SAVE]: () => jsonResponse(400, { errors: { 'roles[1].permissions': ['Nope.'] } }),
    })
    renderApp('/admin/roles')
    const staff = await screen.findByRole('group', { name: /^Staff/ })
    await user.click(within(staff).getByRole('checkbox', { name: 'Users' }))
    await user.click(within(screen.getByRole('group', { name: /^Investor/ })).getByRole('checkbox', { name: 'Inquiries' }))

    await user.click(save())

    expect(await screen.findByRole('list', { name: 'Role errors' })).toHaveTextContent('Investor: Nope.')
    expect(within(screen.getByRole('group', { name: /^Investor/ })).getByRole('checkbox', { name: 'Inquiries' })).toHaveAttribute('aria-invalid', 'true')
    expect(within(staff).getByRole('checkbox', { name: 'Users' })).not.toHaveAttribute('aria-invalid')
  })
})

describe('RolesPage access', () => {
  it.each(['Staff', 'Investor'] as const)('denies %s the page', async (role) => {
    const api = mockApi({ ...signedIn(role), [ROLES]: () => rolesMatrix() })

    renderApp('/admin/roles')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
    expect(api.callsTo(ROLES)).toHaveLength(0)
  })

  it('puts a Roles link after System Config in the superadmin navigation', async () => {
    mockApi(rolesServer().routes)

    renderApp('/admin/roles')

    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    const links = within(nav).getAllByRole('link').map((link) => link.textContent)
    expect(links.indexOf('Roles')).toBe(links.indexOf('System Config') + 1)
    expect(within(nav).getByRole('link', { name: 'Roles' })).toHaveAttribute('href', '/admin/roles')
  })
})

const CREATE = 'POST /api/admin/roles'

describe('RolesPage add role', () => {
  it('adds a role and shows it as a new row with nothing ticked', async () => {
    const server = rolesServer()
    mockApi({
      ...server.routes,
      [CREATE]: (request: MockRequest) => {
        server.matrix.roles.push(customRole((request.body as { name: string }).name))
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), '  Cashier ')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await screen.findByText('Role added.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(box('Cashier', 'Products')).not.toBeChecked()
    expect(box('Cashier', 'Products')).toBeEnabled()
    expect(box('Cashier', 'System Config')).toBeDisabled() // reserved, like every non-SuperAdmin role
    expect(roleHeader('Cashier')).toHaveTextContent('0 users')
  })

  it('shows the name error under the field and keeps the dialog open', async () => {
    mockApi({
      ...rolesServer().routes,
      [CREATE]: () => jsonResponse(400, { errors: { name: ['A role with this name already exists.'] } }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), 'Staff')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await within(dialog).findByText('A role with this name already exists.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Role name')).toBeInvalid()
  })

  it('shows a server message that is not about the name at the top of the dialog', async () => {
    mockApi({
      ...rolesServer().routes,
      [CREATE]: () => jsonResponse(409, { title: 'These roles were changed by someone else. Reload and try again.' }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), 'Cashier')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('These roles were changed by someone else. Reload and try again.')
  })

  it('returns focus to the Add role button on Cancel', async () => {
    mockApi(rolesServer().routes)
    const user = userEvent.setup()
    await openPage()
    const button = screen.getByRole('button', { name: 'Add role' })

    await user.click(button)
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(button).toHaveFocus()
  })

  it('disables Add role while the matrix has unsaved ticks and says why', async () => {
    mockApi(rolesServer().routes)
    const user = userEvent.setup()
    await openPage()
    expect(screen.getByRole('button', { name: 'Add role' })).toBeEnabled()

    await user.click(box('Staff', 'Dashboard'))

    expect(screen.getByRole('button', { name: 'Add role' })).toBeDisabled()
    expect(screen.getByText('Save or discard your changes before adding, renaming or deleting roles.')).toBeInTheDocument()

    await user.click(discard())
    expect(screen.getByRole('button', { name: 'Add role' })).toBeEnabled()
  })

  it('marks the four built-in roles', async () => {
    mockApi(rolesServer().routes)
    await openPage()

    const table = screen.getByRole('table', { name: 'Role access matrix' })
    expect(within(table).getAllByText('Built-in')).toHaveLength(4)
  })
})

const RENAME = 'PUT /api/admin/roles/Cashier'
const DELETE = 'DELETE /api/admin/roles/Cashier'

function withCashier(userCount = 0) {
  const server = rolesServer()
  server.matrix.roles.push(customRole('Cashier', { permissions: ['products'], userCount }))
  return server
}

describe('RolesPage element ids for a role name with spaces', () => {
  /** Every aria-describedby token must name an element that exists, and no id may contain whitespace. */
  function expectWellFormedIds() {
    const ids = Array.from(document.querySelectorAll('[id]')).map((element) => element.id)
    expect(ids.filter((id) => /\s/.test(id))).toEqual([])
    expect(new Set(ids).size).toBe(ids.length)
    const described = Array.from(document.querySelectorAll('[aria-describedby]'))
    expect(described.length).toBeGreaterThan(0)
    for (const element of described)
      for (const token of element.getAttribute('aria-describedby')!.split(/\s+/).filter(Boolean))
        expect(document.getElementById(token), `aria-describedby token "${token}"`).not.toBeNull()
  }

  function headCashierServer() {
    const server = rolesServer()
    server.matrix.roles.push(customRole('Head Cashier', { permissions: ['products'] }))
    return server
  }

  const failToSave = (server: ReturnType<typeof rolesServer>) => ({
    ...server.routes,
    // Head Cashier is the only changed role, so it is roles[0] in the request.
    [SAVE]: () => jsonResponse(400, { errors: { 'roles[0].permissions': ['Nope.'] } }),
  })

  it('links the save error to the checkboxes of the table with ids a describedby list can use', async () => {
    const user = userEvent.setup()
    mockApi(failToSave(headCashierServer()))
    await openPage()

    await user.click(box('Head Cashier', 'Users'))
    await user.click(save())

    expect(await screen.findByRole('list', { name: 'Role errors' })).toHaveTextContent('Head Cashier: Nope.')
    expect(box('Head Cashier', 'Users')).toHaveAccessibleDescription('Head Cashier: Nope.')
    expectWellFormedIds()
  })

  it('does the same in the cards, for the module descriptions and the save error', async () => {
    stubViewport(375)
    const user = userEvent.setup()
    mockApi(failToSave(headCashierServer()))
    renderApp('/admin/roles')
    const card = await screen.findByRole('group', { name: /^Head Cashier/ })
    expectWellFormedIds()
    expect(within(card).getByRole('checkbox', { name: 'Products' })).toHaveAccessibleDescription('Products, categories and stock movements.')

    await user.click(within(card).getByRole('checkbox', { name: 'Users' }))
    await user.click(save())

    await screen.findByRole('list', { name: 'Role errors' })
    expect(within(card).getByRole('checkbox', { name: 'Users' })).toHaveAccessibleDescription(
      'Staff and investor accounts. Head Cashier: Nope.',
    )
    expectWellFormedIds()
  })
})

describe('RolesPage rename and delete', () => {
  it('offers Rename and Delete on a custom role only', async () => {
    mockApi(withCashier().routes)
    await openPage()

    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeEnabled()
    for (const builtIn of ['SuperAdmin', 'Owner', 'Staff', 'Investor']) {
      expect(screen.queryByRole('button', { name: `Rename ${builtIn}` })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: `Delete ${builtIn}` })).not.toBeInTheDocument()
    }
  })

  it('renames a role, warning that its accounts are signed out', async () => {
    const server = withCashier(2)
    const calls = mockApi({
      ...server.routes,
      [RENAME]: (request: MockRequest) => {
        server.matrix.roles.find((r) => r.name === 'Cashier')!.name = (request.body as { name: string }).name
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Rename Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Rename Cashier' })
    expect(within(dialog).getByText('Everyone with this role (2 accounts) will be signed out once.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Role name')).toHaveValue('Cashier')
    await user.clear(within(dialog).getByLabelText('Role name'))
    await user.type(within(dialog).getByLabelText('Role name'), 'Teller')
    await user.click(within(dialog).getByRole('button', { name: 'Rename role' }))

    expect(await screen.findByText('Role renamed.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(box('Teller', 'Products')).toBeChecked()
    expect(screen.queryByRole('checkbox', { name: 'Cashier can access Products' })).not.toBeInTheDocument()
    expect(calls.callsTo(RENAME)[0].body).toEqual({ name: 'Teller' })
  })

  it('shows a rename error under the field', async () => {
    mockApi({
      ...withCashier().routes,
      [RENAME]: () => jsonResponse(400, { errors: { name: ['A role with this name already exists.'] } }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Rename Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Rename Cashier' })
    await user.click(within(dialog).getByRole('button', { name: 'Rename role' }))

    expect(await within(dialog).findByText('A role with this name already exists.')).toBeInTheDocument()
  })

  it('deletes an empty role after a confirmation', async () => {
    const server = withCashier(0)
    mockApi({
      ...server.routes,
      [DELETE]: () => {
        server.matrix.roles = server.matrix.roles.filter((r) => r.name !== 'Cashier')
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await screen.findByText('Role deleted.')).toBeInTheDocument()
    expect(screen.queryByRole('checkbox', { name: 'Cashier can access Products' })).not.toBeInTheDocument()
  })

  it('does not allow deleting a role that still has accounts, and says how many', async () => {
    const calls = mockApi(withCashier(3).routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })

    expect(within(dialog).getByText('3 accounts still have this role. Move them first.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Delete role' })).toBeDisabled()
    expect(calls.callsTo(DELETE)).toHaveLength(0)
  })

  it('uses the singular for one account', async () => {
    mockApi(withCashier(1).routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })

    expect(within(dialog).getByText('1 account still has this role. Move it first.')).toBeInTheDocument()
  })

  it('shows the server refusal when the count was stale', async () => {
    mockApi({
      ...withCashier(0).routes,
      [DELETE]: () => jsonResponse(409, { title: '1 account still has this role. Move it first.' }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('1 account still has this role. Move it first.')
  })

  it('disables Rename and Delete while the matrix has unsaved ticks', async () => {
    mockApi(withCashier().routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(box('Staff', 'Dashboard'))

    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeDisabled()
  })

  it('points the disabled Add, Rename and Delete buttons at the unsaved-changes hint', async () => {
    mockApi(withCashier().routes)
    const user = userEvent.setup()
    await openPage()
    expect(screen.getByRole('button', { name: 'Add role' })).not.toHaveAttribute('aria-describedby')
    expect(screen.getByRole('button', { name: 'Rename Cashier' })).not.toHaveAttribute('aria-describedby')

    await user.click(box('Staff', 'Dashboard'))

    const hint = 'Save or discard your changes before adding, renaming or deleting roles.'
    expect(screen.getByRole('button', { name: 'Add role' })).toHaveAccessibleDescription(hint)
    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toHaveAccessibleDescription(hint)
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toHaveAccessibleDescription(hint)
  })

  it('offers the same actions on the cards of a narrow screen', async () => {
    stubViewport(500)
    mockApi(withCashier().routes)
    renderApp('/admin/roles')

    expect(await screen.findByRole('button', { name: 'Rename Cashier' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rename Staff' })).not.toBeInTheDocument()
  })
})
