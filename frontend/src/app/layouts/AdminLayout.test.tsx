import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, describe, expect, it } from 'vitest'
import type { Role } from '@/features/auth'
import { ProtectedRoute } from '@/features/auth'
import { AppProviders } from '../AppProviders'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { AdminLayout } from './AdminLayout'

/** jsdom has no media queries, so a test says whether the viewport is wide (sidebar) or narrow (drawer). */
function stubViewport(initial: 'desktop' | 'mobile') {
  let matches = initial === 'desktop'
  const listeners = new Set<() => void>()
  Object.defineProperty(window, 'matchMedia', {
    configurable: true,
    writable: true,
    value: (query: string) => ({
      get matches() {
        return matches
      },
      media: query,
      addEventListener: (_type: string, listener: () => void) => listeners.add(listener),
      removeEventListener: (_type: string, listener: () => void) => listeners.delete(listener),
    }),
  })
  return {
    resize(to: 'desktop' | 'mobile') {
      matches = to === 'desktop'
      act(() => listeners.forEach((listener) => listener()))
    },
  }
}

afterEach(() => {
  delete (window as { matchMedia?: unknown }).matchMedia
  document.body.style.overflow = ''
})

function renderAdmin(role: Role, url = '/admin', fullName?: string, routes: Parameters<typeof mockApi>[0] = {}) {
  const api = mockApi({ ...signedIn(role, fullName), ...routes })
  const view = render(
    <AppProviders>
      <MemoryRouter initialEntries={[url]}>
        <Routes>
          <Route path="/" element={<p>Shop page</p>} />
          <Route path="admin/login" element={<p>Login page</p>} />
          <Route path="admin" element={<ProtectedRoute />}>
            <Route element={<AdminLayout />}>
              <Route index element={<p>Admin home</p>} />
              <Route path="dashboard" element={<p>Dashboard page</p>} />
              <Route path="products" element={<p>Products page</p>} />
              <Route path="inquiries" element={<p>Inquiries page</p>} />
              <Route path="sales" element={<p>Sales page</p>} />
              <Route path="sales/new" element={<p>New sale page</p>} />
              <Route path="sales/cash-count" element={<p>Cash count page</p>} />
              <Route path="sales/:id" element={<p>Sale page</p>} />
              <Route path="users" element={<p>Users page</p>} />
            </Route>
          </Route>
        </Routes>
      </MemoryRouter>
    </AppProviders>,
  )
  return Object.assign(view, api)
}

const adminNav = () => screen.findByRole('navigation', { name: 'Admin' })
const linkNames = (nav: HTMLElement) => within(nav).getAllByRole('link').map((link) => link.textContent)
const groupButton = (nav: HTMLElement, name: string) => within(nav).getByRole('button', { name })
/** Every link a role can reach, after opening each group. */
async function allLinkNames(user: ReturnType<typeof userEvent.setup>, nav: HTMLElement) {
  for (const button of within(nav).queryAllByRole('button', { expanded: false })) await user.click(button)
  return linkNames(nav)
}
const menuButton = () => screen.getByRole('button', { name: 'Menu' })
const sidebar = () => document.getElementById('admin-sidebar')!

describe('admin sidebar on a wide screen', () => {
  it.each([
    ['SuperAdmin', ['Dashboard', 'Products', 'Purchasing', 'Inquiries', 'Sales list', 'Cash count', 'Reports', 'Users', 'System Config', 'Roles', 'Audit log', 'View shop']],
    ['Owner', ['Dashboard', 'Products', 'Purchasing', 'Inquiries', 'Sales list', 'Cash count', 'Reports', 'Users', 'Audit log', 'View shop']],
    ['Staff', ['Products', 'Purchasing', 'Inquiries', 'Sales list', 'Cash count', 'View shop']],
    ['Investor', ['Dashboard', 'Reports', 'View shop']],
  ] as const)('shows exactly the links a %s may use, in order, and a Sign out button', async (role, expected) => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin(role)

    const nav = await adminNav()

    expect(await allLinkNames(user, nav)).toEqual(expected)
    expect(within(nav).getByRole('button', { name: 'Sign out' })).toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: 'View shop' })).toHaveAttribute('href', '/')
  })

  it('is always shown (no Menu button, nothing hidden) and puts the brand in the top bar', async () => {
    stubViewport('desktop')
    renderAdmin('Staff')

    await adminNav()

    expect(screen.queryByRole('button', { name: 'Menu' })).not.toBeInTheDocument()
    expect(sidebar()).not.toHaveAttribute('hidden')
    expect(screen.getByRole('link', { name: 'Medical Depot Admin' })).toHaveAttribute('href', '/admin')
  })

  it('shows the signed-in user name and role at the bottom of the sidebar', async () => {
    stubViewport('desktop')
    renderAdmin('Staff', '/admin', 'Sam Santos')

    const nav = await adminNav()

    expect(within(nav).getByText('Sam Santos')).toBeInTheDocument()
    expect(within(nav).getByText('Staff')).toBeInTheDocument()
  })

  it('marks the current page with aria-current', async () => {
    stubViewport('desktop')
    renderAdmin('Owner', '/admin/products')

    const nav = await adminNav()

    expect(within(nav).getByRole('link', { name: 'Products' })).toHaveAttribute('aria-current', 'page')
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).not.toHaveAttribute('aria-current')
  })

  it('keeps the page content next to the sidebar and works without matchMedia', async () => {
    renderAdmin('Owner', '/admin/dashboard') // no stub at all: treated as a wide screen

    const nav = await adminNav()

    expect(nav).toBeVisible()
    expect(screen.getByText('Dashboard page')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Menu' })).not.toBeInTheDocument()
  })

  it('signs out and returns to the login route', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin('Staff')

    await user.click(within(await adminNav()).getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByText('Login page')).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
  })
})

describe('collapsible menu groups', () => {
  it('starts closed away from their pages and opens and closes on a click', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin('Owner', '/admin/dashboard')
    const nav = await adminNav()
    const inventory = groupButton(nav, 'Inventory')

    expect(inventory).toHaveAttribute('aria-expanded', 'false')
    expect(within(nav).queryByRole('link', { name: 'Purchasing' })).not.toBeInTheDocument()
    expect(groupButton(nav, 'Administration')).toHaveAttribute('aria-expanded', 'false')

    await user.click(inventory)

    expect(inventory).toHaveAttribute('aria-expanded', 'true')
    expect(within(nav).getByRole('link', { name: 'Purchasing' })).toHaveAttribute('href', '/admin/purchasing')

    await user.click(inventory)

    expect(inventory).toHaveAttribute('aria-expanded', 'false')
    expect(within(nav).queryByRole('link', { name: 'Purchasing' })).not.toBeInTheDocument()
  })

  it.each([
    ['Inventory', '/admin/products', 'Products'],
    ['Administration', '/admin/users', 'Users'],
  ])('starts %s open on one of its pages, and lets it be collapsed and reopened', async (group, url, link) => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin('Owner', url)
    const nav = await adminNav()
    const button = groupButton(nav, group)

    expect(button).toHaveAttribute('aria-expanded', 'true')

    await user.click(button)

    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(within(nav).queryByRole('link', { name: link })).not.toBeInTheDocument()
    // Folded away, the heading still says where you are.
    expect(button).toHaveClass('admin-nav__group--current')

    await user.click(button)

    expect(within(nav).getByRole('link', { name: link })).toHaveAttribute('aria-current', 'page')
    expect(button).not.toHaveClass('admin-nav__group--current')
  })

  it('opens the group again when another of its pages is visited', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin('Owner', '/admin/products')
    const nav = await adminNav()
    await user.click(groupButton(nav, 'Inventory'))

    await user.click(within(nav).getByRole('link', { name: 'Inquiries' }))

    expect(groupButton(nav, 'Inventory')).toHaveAttribute('aria-expanded', 'false')

    await user.click(groupButton(nav, 'Inventory'))
    await user.click(within(nav).getByRole('link', { name: 'Products' }))

    expect(groupButton(nav, 'Inventory')).toHaveAttribute('aria-expanded', 'true')
  })

  it.each([
    ['/admin/sales', 'Sales list'],
    ['/admin/sales/new', 'Sales list'],
    ['/admin/sales/s1', 'Sales list'],
    ['/admin/sales/cash-count', 'Cash count'],
  ])('opens Sales on %s and marks only %s', async (url, current) => {
    stubViewport('desktop')
    renderAdmin('Staff', url)
    const nav = await adminNav()

    expect(groupButton(nav, 'Sales')).toHaveAttribute('aria-expanded', 'true')
    const marked = within(nav).getAllByRole('link').filter((link) => link.getAttribute('aria-current') === 'page')
    expect(marked.map((link) => link.textContent)).toEqual([current])
    expect(within(nav).getByRole('link', { name: 'Cash count' })).toHaveAttribute('href', '/admin/sales/cash-count')
  })

  it('leaves an opened group open while moving between pages', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    renderAdmin('Owner', '/admin/dashboard')
    const nav = await adminNav()

    await user.click(groupButton(nav, 'Inventory'))
    await user.click(within(nav).getByRole('link', { name: 'Products' }))
    await user.click(within(nav).getByRole('link', { name: 'Inquiries' }))

    expect(groupButton(nav, 'Inventory')).toHaveAttribute('aria-expanded', 'true')
  })

  it('shows a plain link, not a group, when the role can use only one item of it', async () => {
    stubViewport('desktop')
    renderAdmin('Staff', '/admin', undefined, {
      'GET /api/auth/me': () => ({ id: 'u1', username: 'u', fullName: 'U', roles: ['Staff'], permissions: ['products', 'inquiries'] }),
    })
    const nav = await adminNav()

    expect(linkNames(nav)).toEqual(['Products', 'Inquiries', 'View shop'])
    expect(within(nav).queryByRole('button', { name: 'Inventory' })).not.toBeInTheDocument()
  })

  it('has no group at all for an Investor', async () => {
    stubViewport('desktop')
    renderAdmin('Investor')
    const nav = await adminNav()

    expect(within(nav).queryByRole('button', { name: /Inventory|Administration|Sales/ })).not.toBeInTheDocument()
  })

  it('keeps the drawer open when a group is opened on a narrow screen', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Owner')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    await user.click(screen.getByRole('button', { name: 'Administration' }))

    expect(menuButton()).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('link', { name: 'Audit log' })).toBeInTheDocument()
  })
})

describe('notification bell in the top bar', () => {
  const alerts = {
    'GET /api/notifications': () => ({
      items: [
        { kind: 'follow-up', subjectId: 'i1', read: false, productId: null, productName: null, lotNumber: null, days: 0, quantity: null, reorderLevel: null, customerName: 'Maria Santos' },
        { kind: 'low-stock', subjectId: 'p1', read: false, productId: 'p1', productName: 'Vitamin C', lotNumber: null, days: null, quantity: 0, reorderLevel: 10, customerName: null },
        { kind: 'low-stock', subjectId: 'p2', read: false, productId: 'p2', productName: 'Ibuprofen', lotNumber: null, days: null, quantity: 2, reorderLevel: 10, customerName: null },
      ],
      unreadCount: 3,
      totalCount: 3,
    }),
    'POST /api/notifications/read': () => new Response(null, { status: 204 }),
  }

  it('shows for a Staff user (products and inquiries), on the right of the bar', async () => {
    stubViewport('desktop')
    renderAdmin('Staff', '/admin', undefined, alerts)

    const bell = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    expect(within(screen.getByRole('banner')).getByRole('button', { name: /Notifications/ })).toBe(bell)
    expect(bell.closest('.admin-topbar__actions')).not.toBeNull()
  })

  it('is absent for an Investor, who holds neither products nor inquiries', async () => {
    stubViewport('desktop')
    const api = renderAdmin('Investor', '/admin', undefined, alerts)

    await adminNav()

    expect(screen.queryByRole('button', { name: /Notifications/ })).not.toBeInTheDocument()
    expect(api.callsTo('GET /api/notifications')).toHaveLength(0)
  })

  it('sits next to the Menu button on a narrow screen', async () => {
    stubViewport('mobile')
    renderAdmin('Staff', '/admin', undefined, alerts)

    const bell = await screen.findByRole('button', { name: 'Notifications, 3 unread' })

    expect(menuButton().parentElement).toBe(bell.closest('.admin-topbar__actions'))
    expect(bell.parentElement?.nextElementSibling).toBe(menuButton())
  })

  it('follows a row of the panel and closes it', async () => {
    const user = userEvent.setup()
    stubViewport('desktop')
    const api = renderAdmin('Owner', '/admin', undefined, alerts)

    await user.click(await screen.findByRole('button', { name: 'Notifications, 3 unread' }))
    await user.click(screen.getByRole('link', { name: 'Call back Maria Santos, due today (unread)' }))

    expect(screen.getByText('Inquiries page')).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Notifications' })).not.toBeInTheDocument()
    expect(api.callsTo('POST /api/notifications/read')).toHaveLength(1)
  })
})

describe('admin menu drawer on a narrow screen', () => {
  it('starts closed: the Menu button is collapsed and no link is reachable', async () => {
    stubViewport('mobile')
    renderAdmin('Owner')

    const button = await screen.findByRole('button', { name: 'Menu' })

    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(button).toHaveAttribute('aria-controls', 'admin-sidebar')
    expect(sidebar()).toHaveAttribute('hidden')
    expect(sidebar()).toHaveAttribute('data-open', 'false')
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Products' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Sign out' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Medical Depot Admin' })).toBeInTheDocument()
    expect(document.body.style.overflow).toBe('')
  })

  it('opens from the Menu button with the same links, moves focus in and locks body scroll', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Staff')

    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    expect(menuButton()).toHaveAttribute('aria-expanded', 'true')
    expect(sidebar()).not.toHaveAttribute('hidden')
    expect(sidebar()).toHaveAttribute('data-open', 'true')
    const nav = screen.getByRole('navigation', { name: 'Admin' })
    expect(linkNames(nav)).toEqual(['Inquiries', 'View shop'])
    expect(within(nav).getByRole('button', { name: 'Sign out' })).toBeInTheDocument()
    expect(groupButton(nav, 'Inventory')).toHaveFocus()
    expect(document.body.style.overflow).toBe('hidden')
  })

  it('closes when the Menu button is pressed again', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Staff')

    await user.click(await screen.findByRole('button', { name: 'Menu' }))
    await user.click(menuButton())

    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(sidebar()).toHaveAttribute('hidden')
  })

  it('closes on Escape, returns focus to the Menu button and releases body scroll', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Owner')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    await user.keyboard('{Escape}')

    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(sidebar()).toHaveAttribute('hidden')
    expect(screen.queryByRole('link', { name: 'Products' })).not.toBeInTheDocument()
    expect(menuButton()).toHaveFocus()
    expect(document.body.style.overflow).toBe('')
  })

  it('closes when a link is chosen, navigates there and gives focus back to the Menu button', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Owner')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))
    await user.click(screen.getByRole('button', { name: 'Inventory' }))

    await user.click(within(screen.getByRole('navigation', { name: 'Admin' })).getByRole('link', { name: 'Products' }))

    expect(screen.getByText('Products page')).toBeInTheDocument()
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(sidebar()).toHaveAttribute('hidden')
    expect(menuButton()).toHaveFocus()
    expect(document.body.style.overflow).toBe('')
  })

  it('also closes when the link points at the page that is already open', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Owner', '/admin/products')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    await user.click(within(screen.getByRole('navigation', { name: 'Admin' })).getByRole('link', { name: 'Products' }))

    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
  })

  it('closes when View shop is chosen', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Staff')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    await user.click(screen.getByRole('link', { name: 'View shop' }))

    expect(await screen.findByText('Shop page')).toBeInTheDocument()
    expect(document.body.style.overflow).toBe('')
  })

  it('closes on a backdrop click and with the Close menu button', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Owner')

    await user.click(await screen.findByRole('button', { name: 'Menu' }))
    await user.click(screen.getByTestId('admin-backdrop'))
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByTestId('admin-backdrop')).not.toBeInTheDocument()
    expect(menuButton()).toHaveFocus()

    await user.click(menuButton())
    await user.click(screen.getByRole('button', { name: 'Close menu' }))
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(menuButton()).toHaveFocus()
  })

  it('keeps Tab inside the open drawer', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    renderAdmin('Staff')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))
    const close = screen.getByRole('button', { name: 'Close menu' })
    const signOut = screen.getByRole('button', { name: 'Sign out' })

    signOut.focus()
    await user.tab()
    expect(close).toHaveFocus()
    await user.tab({ shift: true })
    expect(signOut).toHaveFocus()
  })

  it('releases body scroll when the layout unmounts while the drawer is open', async () => {
    const user = userEvent.setup()
    stubViewport('mobile')
    const view = renderAdmin('Owner')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))
    expect(document.body.style.overflow).toBe('hidden')

    view.unmount()

    expect(document.body.style.overflow).toBe('')
  })

  it('becomes the plain sidebar when the screen grows wide, and the drawer when it shrinks again', async () => {
    const user = userEvent.setup()
    const viewport = stubViewport('mobile')
    renderAdmin('Owner')
    await user.click(await screen.findByRole('button', { name: 'Menu' }))

    viewport.resize('desktop')

    expect(screen.queryByRole('button', { name: 'Menu' })).not.toBeInTheDocument()
    expect(sidebar()).not.toHaveAttribute('hidden')
    expect(screen.queryByTestId('admin-backdrop')).not.toBeInTheDocument()
    expect(document.body.style.overflow).toBe('')

    viewport.resize('mobile')

    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(sidebar()).toHaveAttribute('hidden')
  })
})
