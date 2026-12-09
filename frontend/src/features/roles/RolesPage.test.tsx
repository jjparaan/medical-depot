import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { PermissionKey } from '@/features/auth'
import type { RoleUpdate, RolesMatrix } from './types'
import { signedIn } from '@/shared/test/auth'
import { customRole, rolesMatrix } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const ROLES = 'GET /api/admin/roles'
const SAVE = 'PUT /api/admin/roles'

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

/** The checkbox for a module of the SELECTED role: select the role first (see pick). */
const box = (role: string, module: string) => screen.getByRole('checkbox', { name: `${role} can access ${module}` })
const roleList = () => screen.getByRole('list', { name: 'Roles' })
/** A role's button in the left list (its name comes first, so a name prefix finds it). */
const roleItem = (role: string) => within(roleList()).getByRole('button', { name: new RegExp(`^${role}`) })
const modules = (role: string) => screen.getByRole('region', { name: `Modules for ${role}` })
type User = ReturnType<typeof userEvent.setup>
/** Selects a role in the list, which shows its checklist. */
const pick = (user: User, role: string) => user.click(roleItem(role))
const save = () => screen.getByRole('button', { name: 'Save' })
const discard = () => screen.getByRole('button', { name: 'Discard' })

async function openPage() {
  renderApp('/admin/roles')
  await screen.findByRole('list', { name: 'Roles' })
}

describe('RolesPage', () => {
  it('shows the heading, the helper text and the role list with the first role selected', async () => {
    mockApi(rolesServer().routes)

    await openPage()

    expect(screen.getByRole('heading', { name: 'Roles' })).toBeInTheDocument()
    expect(
      screen.getByText(
        'Choose which modules each role can open. Changes apply immediately. SuperAdmin always has full access and cannot be changed.',
      ),
    ).toBeInTheDocument()
    const names = within(roleList()).getAllByRole('listitem').map((item) => item.querySelector('.roles-role-name')?.textContent)
    expect(names).toEqual(['SuperAdmin', 'Owner', 'Staff', 'Investor'])
    expect(roleItem('SuperAdmin')).toHaveAttribute('aria-current', 'true')
    expect(roleItem('Owner')).not.toHaveAttribute('aria-current')
    expect(screen.getByRole('heading', { name: 'SuperAdmin', level: 2 })).toBeInTheDocument()
  })

  it('lists every role with its user count, how many modules it can open and its badges', async () => {
    mockApi(withCashier(2).routes)

    await openPage()

    const summaries = within(roleList())
      .getAllByRole('listitem')
      .map((item) => [item.querySelector('.roles-role-name')?.textContent, item.querySelector('.roles-item__summary')?.textContent])
    expect(summaries).toEqual([
      ['SuperAdmin', '1 user · 7 of 7 modules'],
      ['Owner', '1 user · 5 of 7 modules'],
      ['Staff', '3 users · 2 of 7 modules'],
      ['Investor', '1 user · 2 of 7 modules'],
      ['Cashier', '2 users · 1 of 7 modules'],
    ])
    expect(roleItem('SuperAdmin')).toHaveTextContent('Locked')
    expect(screen.getAllByText('Locked')).toHaveLength(1)
    expect(within(roleList()).getAllByText('Built-in')).toHaveLength(4)
    expect(roleItem('Cashier')).not.toHaveTextContent('Built-in')
    expect(roleItem('Cashier')).not.toHaveTextContent('Locked')
  })

  it('shows the checklist of the role that is clicked, one row per module with its description', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()

    await pick(user, 'Staff')

    expect(roleItem('Staff')).toHaveAttribute('aria-current', 'true')
    expect(roleItem('SuperAdmin')).not.toHaveAttribute('aria-current')
    expect(screen.getByRole('heading', { name: 'Staff', level: 2 })).toBeInTheDocument()
    const rows = within(modules('Staff')).getAllByRole('listitem')
    expect(rows.map((row) => row.textContent)).toEqual([
      'DashboardStock and inquiry summary figures.',
      'ProductsProducts, categories and stock movements.',
      'InquiriesCustomer inquiries and their status.',
      'ReportsInquiry demand and stock reports.',
      'UsersStaff and investor accounts.',
      'System ConfigSuperAdmin onlySystem settings that tune the shop.',
      'RolesSuperAdmin onlyWhich modules each role can open.',
    ])
    // Only the selected role's checkboxes are on screen.
    expect(screen.getAllByRole('checkbox')).toHaveLength(7)
    expect(screen.queryByRole('checkbox', { name: 'Owner can access Products' })).not.toBeInTheDocument()
    expect(box('Staff', 'Products')).toHaveAccessibleDescription('Products, categories and stock movements.')
    expect(screen.getByText('Built-in role')).toBeInTheDocument()
  })

  it('ticks the default grants of each role', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()

    await pick(user, 'Owner')
    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users']) expect(box('Owner', module)).toBeChecked()
    for (const module of ['System Config', 'Roles']) expect(box('Owner', module)).not.toBeChecked()
    await pick(user, 'Staff')
    expect(box('Staff', 'Products')).toBeChecked()
    expect(box('Staff', 'Inquiries')).toBeChecked()
    expect(box('Staff', 'Dashboard')).not.toBeChecked()
    await pick(user, 'Investor')
    expect(box('Investor', 'Dashboard')).toBeChecked()
    expect(box('Investor', 'Reports')).toBeChecked()
    expect(box('Investor', 'Products')).not.toBeChecked()
  })

  it('says in the detail header what kind of role is selected, with the user count for a custom role', async () => {
    const user = userEvent.setup()
    mockApi(withCashier(1).routes)
    await openPage()

    expect(screen.getByText('Locked: SuperAdmin always has full access')).toBeInTheDocument()
    await pick(user, 'Cashier')
    expect(screen.getByText('1 user · custom role')).toBeInTheDocument()
    await pick(user, 'Owner')
    expect(screen.getByText('Built-in role')).toBeInTheDocument()
  })

  it('shows the SuperAdmin checklist checked and disabled, marked Locked in text', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()

    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users', 'System Config', 'Roles']) {
      expect(box('SuperAdmin', module)).toBeChecked()
      expect(box('SuperAdmin', module)).toBeDisabled()
    }
    expect(within(roleItem('SuperAdmin')).getByText('Locked')).toBeVisible()
    expect(screen.queryByText('SuperAdmin only')).not.toBeInTheDocument() // locked, not "SuperAdmin only"

    await user.click(box('SuperAdmin', 'Roles'))
    expect(box('SuperAdmin', 'Roles')).toBeChecked()
    expect(save()).toBeDisabled()
    expect(api.callsTo(SAVE)).toHaveLength(0)
  })

  it('keeps Save and Discard disabled until something changes', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')

    expect(save()).toBeDisabled()
    expect(discard()).toBeDisabled()

    await user.click(box('Staff', 'Users'))
    expect(save()).toBeEnabled()
    expect(discard()).toBeEnabled()

    await user.click(box('Staff', 'Users')) // back to what is stored
    expect(save()).toBeDisabled()
  })

  it('marks changed rows and roles with text, not only colour, and clears the marks when an edit is undone', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')

    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
    expect(screen.queryByText('Unsaved changes')).not.toBeInTheDocument()

    await user.click(box('Staff', 'Users'))
    await user.click(box('Staff', 'Products'))

    expect(screen.getAllByText('Changed')).toHaveLength(2)
    expect(within(roleItem('Staff')).getByText('Unsaved changes')).toBeInTheDocument()
    expect(within(roleItem('Owner')).queryByText('Unsaved changes')).not.toBeInTheDocument()
    expect(screen.getByText('Built-in role · unsaved changes')).toBeInTheDocument()
    expect(roleItem('Staff')).toHaveTextContent('3 users · 2 of 7 modules') // Users on, Products off

    await user.click(box('Staff', 'Users'))
    await user.click(box('Staff', 'Products'))

    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
    expect(within(roleItem('Staff')).queryByText('Unsaved changes')).not.toBeInTheDocument()
  })

  it('keeps a draft when another role is selected and back, and flags it in the list meanwhile', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')
    await user.click(box('Staff', 'Users'))

    await pick(user, 'Owner')

    expect(screen.getByRole('heading', { name: 'Owner', level: 2 })).toBeInTheDocument()
    expect(within(roleItem('Staff')).getByText('Unsaved changes')).toBeInTheDocument()
    expect(roleItem('Staff')).toHaveTextContent('3 users · 3 of 7 modules') // the draft is counted
    expect(save()).toBeEnabled()

    await pick(user, 'Staff')

    expect(box('Staff', 'Users')).toBeChecked()
    expect(screen.getAllByText('Changed')).toHaveLength(1)
  })

  it('sends one PUT with only the changed roles when two roles are edited, then says how many were saved', async () => {
    const user = userEvent.setup()
    const server = rolesServer()
    const api = mockApi(server.routes)
    await openPage()

    await pick(user, 'Staff')
    await user.click(box('Staff', 'Users'))
    await pick(user, 'Investor')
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
    expect(save()).toBeDisabled()
    expect(screen.queryByText('Changed')).not.toBeInTheDocument()
    expect(screen.queryByText('Unsaved changes')).not.toBeInTheDocument()
    await pick(user, 'Staff')
    expect(box('Staff', 'Users')).toBeChecked()
  })

  it('sends the permissions in registry order whatever order the boxes were ticked in', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Investor')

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
    await pick(user, 'Investor')

    await user.click(box('Investor', 'Dashboard'))
    await user.click(box('Investor', 'Reports'))
    await user.click(save())

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)[0].body).toEqual({ roles: [{ name: 'Investor', permissions: [] }] })
    expect(box('Investor', 'Dashboard')).not.toBeChecked()
    expect(roleItem('Investor')).toHaveTextContent('0 of 7 modules')
  })

  it('saves when Enter is pressed on a checkbox, and sends nothing when nothing changed', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')

    box('Staff', 'Users').focus()
    await user.keyboard('{Enter}')
    expect(api.callsTo(SAVE)).toHaveLength(0)

    await user.keyboard(' ') // Space ticks the focused checkbox
    expect(box('Staff', 'Users')).toBeChecked()
    await user.keyboard('{Enter}')

    expect(await screen.findByRole('status')).toHaveTextContent('Saved 1 role.')
    expect(api.callsTo(SAVE)).toHaveLength(1)
  })

  it('Discard puts every edit back, on every role', async () => {
    const user = userEvent.setup()
    const api = mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')
    await user.click(box('Staff', 'Users'))
    await pick(user, 'Owner')
    await user.click(box('Owner', 'Dashboard'))

    await user.click(discard())

    expect(box('Owner', 'Dashboard')).toBeChecked()
    await pick(user, 'Staff')
    expect(box('Staff', 'Users')).not.toBeChecked()
    expect(screen.queryByText('Unsaved changes')).not.toBeInTheDocument()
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
    await pick(user, 'Staff')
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

  describe('scrolling', () => {
    it('scrolls the role list and the checklist inside their cards, with the detail header outside the scroll area', async () => {
      const user = userEvent.setup()
      mockApi(rolesServer().routes)
      await openPage()
      await pick(user, 'Staff')

      // jsdom cannot measure layout: these classes carry the max-height and overflow rules in global.css.
      expect(roleList()).toHaveClass('roles-list')
      expect(roleList().closest('.roles-panel')).toBeInTheDocument()
      expect(modules('Staff')).toHaveClass('roles-detail__body')
      expect(modules('Staff').closest('.roles-panel')).toBeInTheDocument()
      expect(modules('Staff')).not.toContainElement(screen.getByRole('heading', { name: 'Staff', level: 2 }))
      expect(modules('Staff')).toContainElement(box('Staff', 'Users'))
    })

    it('needs no tabindex where the scroll area holds something focusable, and takes focus where it does not', async () => {
      const user = userEvent.setup()
      mockApi(rolesServer().routes)
      await openPage()

      // SuperAdmin: every checkbox is disabled, so the region itself must be focusable to be scrollable by keyboard.
      expect(modules('SuperAdmin')).toHaveAttribute('tabindex', '0')
      await pick(user, 'Staff')
      expect(modules('Staff')).not.toHaveAttribute('tabindex') // has enabled checkboxes
      expect(roleList()).not.toHaveAttribute('tabindex') // has buttons
    })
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
      await pick(user, 'Staff')
      await user.click(box('Staff', 'Users')) // sent as roles[0]
      await pick(user, 'Investor')
      await user.click(box('Investor', 'Inquiries')) // sent as roles[1]

      await user.click(save())

      const errors = await screen.findByRole('list', { name: 'Role errors' })
      expect(errors).toHaveTextContent("Investor: Unknown permission 'x'.")
      expect(errors).not.toHaveTextContent('Staff')
      expect(box('Investor', 'Inquiries')).toHaveAttribute('aria-invalid', 'true')
      expect(box('Investor', 'Inquiries')).toHaveAccessibleDescription(
        "Customer inquiries and their status. Investor: Unknown permission 'x'.",
      )
      expect(screen.getByText("Could not save Investor: Unknown permission 'x'.")).toBeInTheDocument() // in the detail card too
      expect(screen.queryByRole('alert')).not.toBeInTheDocument() // every problem is shown next to its role
      await pick(user, 'Staff')
      expect(box('Staff', 'Users')).not.toHaveAttribute('aria-invalid')
      expect(box('Staff', 'Users')).toBeChecked() // edits are kept for a retry
      expect(screen.queryByText(/^Could not save Staff/)).not.toBeInTheDocument()
    })

    it('selects the role that failed to save when another role was on screen, so the error is not hidden', async () => {
      const user = userEvent.setup()
      mockApi({
        ...rolesServer().routes,
        [SAVE]: () => jsonResponse(400, { errors: { 'roles[1].permissions': ['Nope.'] } }),
      })
      await openPage()
      await pick(user, 'Staff')
      await user.click(box('Staff', 'Users')) // roles[0]
      await pick(user, 'Investor')
      await user.click(box('Investor', 'Inquiries')) // roles[1]
      await pick(user, 'Owner') // neither role is on screen when saving

      await user.click(save())

      expect(await screen.findByRole('list', { name: 'Role errors' })).toHaveTextContent('Investor: Nope.')
      expect(roleItem('Investor')).toHaveAttribute('aria-current', 'true')
      expect(screen.getByText('Could not save Investor: Nope.')).toBeInTheDocument()
      expect(box('Investor', 'Inquiries')).toHaveAttribute('aria-invalid', 'true')
    })

    it('stays on the selected role when that role is one that failed', async () => {
      const user = userEvent.setup()
      mockApi({
        ...rolesServer().routes,
        [SAVE]: () => jsonResponse(400, { errors: { 'roles[0].permissions': ['A.'], 'roles[1].permissions': ['B.'] } }),
      })
      await openPage()
      await pick(user, 'Staff')
      await user.click(box('Staff', 'Users'))
      await pick(user, 'Investor')
      await user.click(box('Investor', 'Inquiries'))

      await user.click(save())

      await screen.findByRole('list', { name: 'Role errors' })
      expect(roleItem('Investor')).toHaveAttribute('aria-current', 'true')
      expect(screen.getByText('Could not save Investor: B.')).toBeInTheDocument()
    })

    it('maps a role-name error to that role too, and clears it when that role is edited', async () => {
      const user = userEvent.setup()
      mockApi({
        ...rolesServer().routes,
        [SAVE]: () => jsonResponse(400, { errors: { 'roles[0].name': ['Role not found.'] } }),
      })
      await openPage()
      await pick(user, 'Owner')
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
      await pick(user, 'Staff')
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
      await pick(user, 'Staff')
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
      expect(screen.queryByRole('list', { name: 'Roles' })).not.toBeInTheDocument()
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
      await screen.findByRole('list', { name: 'Roles' })
      const nav = screen.getByRole('navigation', { name: 'Admin' })
      expect(within(nav).getByRole('link', { name: 'Users' })).toBeInTheDocument()
      expect(api.callsTo('GET /api/auth/me')).toHaveLength(1)

      await pick(user, 'Owner')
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
      await screen.findByRole('list', { name: 'Roles' })

      await pick(user, 'Staff')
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

    for (const role of ['Owner', 'Staff', 'Investor']) {
      await pick(user, role)
      for (const module of ['System Config', 'Roles']) {
        expect(box(role, module)).toBeDisabled()
        expect(box(role, module)).not.toBeChecked()
        expect(box(role, module)).toHaveAttribute('title', 'SuperAdmin only')
        await user.click(box(role, module))
        expect(box(role, module)).not.toBeChecked()
      }
      // The cue is a pill next to the two reserved labels, not on the other modules.
      expect(within(modules(role)).getAllByText('SuperAdmin only')).toHaveLength(2)
      expect(box(role, 'Users')).toBeEnabled()
    }
    expect(save()).toBeDisabled()
    expect(api.callsTo(SAVE)).toHaveLength(0)
  })

  it('puts the "SuperAdmin only" pill on the System Config and Roles rows and no other', async () => {
    const user = userEvent.setup()
    mockApi(rolesServer().routes)
    await openPage()
    await pick(user, 'Staff')

    for (const module of ['System Config', 'Roles']) expect(box('Staff', module).closest('li')).toHaveTextContent('SuperAdmin only')
    for (const module of ['Dashboard', 'Products', 'Inquiries', 'Reports', 'Users'])
      expect(box('Staff', module).closest('li')).not.toHaveTextContent('SuperAdmin only')
  })

  it('never shows a reserved module as ticked for another role, even if the server listed one', async () => {
    const user = userEvent.setup()
    const server = rolesServer()
    server.matrix.roles.find((r) => r.name === 'Owner')!.permissions = ['dashboard', 'system_config']
    mockApi(server.routes)

    await openPage()
    await pick(user, 'Owner')

    expect(box('Owner', 'System Config')).not.toBeChecked()
    expect(box('Owner', 'Dashboard')).toBeChecked()
    expect(roleItem('Owner')).toHaveTextContent('1 of 7 modules')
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
    await pick(user, 'Staff')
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
  it('adds a role, selects it and shows its checklist with nothing ticked', async () => {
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
    expect(screen.getByRole('heading', { name: 'Cashier', level: 2 })).toBeInTheDocument()
    expect(roleItem('Cashier')).toHaveAttribute('aria-current', 'true')
    expect(roleItem('SuperAdmin')).not.toHaveAttribute('aria-current')
    expect(roleItem('Cashier')).toHaveTextContent('0 users · 0 of 7 modules')
    expect(screen.getByText('0 users · custom role')).toBeInTheDocument()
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

    await pick(user, 'Staff')
    await user.click(box('Staff', 'Dashboard'))

    expect(screen.getByRole('button', { name: 'Add role' })).toBeDisabled()
    expect(screen.getByText('Save or discard your changes before adding, renaming or deleting roles.')).toBeInTheDocument()

    await user.click(discard())
    expect(screen.getByRole('button', { name: 'Add role' })).toBeEnabled()
  })

  it('marks the four built-in roles in the list', async () => {
    mockApi(rolesServer().routes)
    await openPage()

    expect(within(roleList()).getAllByText('Built-in')).toHaveLength(4)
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

  it('builds ids from the role position, so a name with a space links the module descriptions and the save error', async () => {
    const user = userEvent.setup()
    mockApi({
      ...headCashierServer().routes,
      // Head Cashier is the only changed role, so it is roles[0] in the request.
      [SAVE]: () => jsonResponse(400, { errors: { 'roles[0].permissions': ['Nope.'] } }),
    })
    await openPage()
    await pick(user, 'Head Cashier')
    expectWellFormedIds()
    expect(box('Head Cashier', 'Products')).toHaveAccessibleDescription('Products, categories and stock movements.')

    await user.click(box('Head Cashier', 'Users'))
    await user.click(save())

    expect(await screen.findByRole('list', { name: 'Role errors' })).toHaveTextContent('Head Cashier: Nope.')
    expect(box('Head Cashier', 'Users')).toHaveAccessibleDescription('Staff and investor accounts. Head Cashier: Nope.')
    expectWellFormedIds()
  })
})

describe('RolesPage rename and delete', () => {
  it('offers Rename and Delete on a custom role only', async () => {
    const user = userEvent.setup()
    mockApi(withCashier().routes)
    await openPage()

    for (const builtIn of ['SuperAdmin', 'Owner', 'Staff', 'Investor']) {
      await pick(user, builtIn)
      expect(screen.queryByRole('button', { name: `Rename ${builtIn}` })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: `Delete ${builtIn}` })).not.toBeInTheDocument()
    }
    await pick(user, 'Cashier')
    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeEnabled()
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
    await pick(user, 'Cashier')

    await user.click(screen.getByRole('button', { name: 'Rename Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Rename Cashier' })
    expect(within(dialog).getByText('Everyone with this role (2 accounts) will be signed out once.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Role name')).toHaveValue('Cashier')
    await user.clear(within(dialog).getByLabelText('Role name'))
    await user.type(within(dialog).getByLabelText('Role name'), 'Teller')
    await user.click(within(dialog).getByRole('button', { name: 'Rename role' }))

    expect(await screen.findByText('Role renamed.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(box('Teller', 'Products')).toBeChecked() // the renamed role stays selected
    expect(roleItem('Teller')).toHaveAttribute('aria-current', 'true')
    expect(screen.getByRole('heading', { name: 'Teller', level: 2 })).toBeInTheDocument()
    expect(within(roleList()).queryByRole('button', { name: /^Cashier/ })).not.toBeInTheDocument()
    expect(calls.callsTo(RENAME)[0].body).toEqual({ name: 'Teller' })
  })

  it('shows a rename error under the field', async () => {
    mockApi({
      ...withCashier().routes,
      [RENAME]: () => jsonResponse(400, { errors: { name: ['A role with this name already exists.'] } }),
    })
    const user = userEvent.setup()
    await openPage()
    await pick(user, 'Cashier')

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
    await pick(user, 'Cashier')

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await screen.findByText('Role deleted.')).toBeInTheDocument()
    expect(within(roleList()).queryByRole('button', { name: /^Cashier/ })).not.toBeInTheDocument()
    expect(roleItem('SuperAdmin')).toHaveAttribute('aria-current', 'true') // back to the first role
    expect(screen.getByRole('heading', { name: 'SuperAdmin', level: 2 })).toBeInTheDocument()
  })

  it('does not allow deleting a role that still has accounts, and says how many', async () => {
    const calls = mockApi(withCashier(3).routes)
    const user = userEvent.setup()
    await openPage()
    await pick(user, 'Cashier')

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
    await pick(user, 'Cashier')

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
    await pick(user, 'Cashier')

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('1 account still has this role. Move it first.')
  })

  it('disables Rename and Delete while the matrix has unsaved ticks', async () => {
    mockApi(withCashier().routes)
    const user = userEvent.setup()
    await openPage()

    await pick(user, 'Staff')
    await user.click(box('Staff', 'Dashboard'))
    await pick(user, 'Cashier') // the draft is on Staff, the buttons are on Cashier

    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeDisabled()
  })

  it('points the disabled Add, Rename and Delete buttons at the unsaved-changes hint', async () => {
    mockApi(withCashier().routes)
    const user = userEvent.setup()
    await openPage()
    await pick(user, 'Cashier')
    expect(screen.getByRole('button', { name: 'Add role' })).not.toHaveAttribute('aria-describedby')
    expect(screen.getByRole('button', { name: 'Rename Cashier' })).not.toHaveAttribute('aria-describedby')

    await pick(user, 'Staff')
    await user.click(box('Staff', 'Dashboard'))
    await pick(user, 'Cashier')

    const hint = 'Save or discard your changes before adding, renaming or deleting roles.'
    expect(screen.getByRole('button', { name: 'Add role' })).toHaveAccessibleDescription(hint)
    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toHaveAccessibleDescription(hint)
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toHaveAccessibleDescription(hint)
  })
})
