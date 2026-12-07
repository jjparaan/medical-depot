import { useEffect, useRef, useState } from 'react'
import type { KeyboardEvent as ReactKeyboardEvent } from 'react'
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { lockBodyScroll } from '../lib/scrollLock'
import { useMediaQuery } from '../lib/useMediaQuery'

/** Must match the breakpoint of the admin layout section in styles/global.css. */
const DESKTOP_QUERY = '(min-width: 900px)'
const SIDEBAR_ID = 'admin-sidebar'
const focusable = 'a[href], button:not([disabled])'

/**
 * The admin area always navigates from a left sidebar, whatever the role. From 900px up it is a fixed column beside the
 * content; on narrower screens it is a drawer that a Menu button in the top bar slides in over a dimmed backdrop.
 */
export function AdminLayout() {
  const { user, logout, hasRole } = useAuth()
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const isDesktop = useMediaQuery(DESKTOP_QUERY)

  // The drawer remembers the page it was opened on, so any route change closes it without an effect.
  const [openedOn, setOpenedOn] = useState<string | null>(null)
  // Growing to a wide screen forgets an open drawer, so shrinking again starts closed.
  if (isDesktop && openedOn !== null) setOpenedOn(null)
  const open = !isDesktop && openedOn === pathname
  const closeMenu = () => setOpenedOn(null)

  const sidebarRef = useRef<HTMLElement>(null)
  const menuButtonRef = useRef<HTMLButtonElement>(null)
  const wasOpen = useRef(false)

  // Focus goes into the drawer when it opens and back to the Menu button when it closes.
  useEffect(() => {
    if (open) {
      wasOpen.current = true
      sidebarRef.current?.querySelector<HTMLElement>('nav a[href]')?.focus()
    } else if (wasOpen.current) {
      wasOpen.current = false
      menuButtonRef.current?.focus()
    }
  }, [open])

  useEffect(() => {
    if (!open) return
    const unlockScroll = lockBodyScroll()
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        setOpenedOn(null)
      }
    }
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      unlockScroll()
    }
  }, [open])

  // Keep Tab inside the open drawer (the page behind it is covered by the backdrop).
  function trapTab(event: ReactKeyboardEvent<HTMLElement>) {
    if (event.key !== 'Tab' || !open) return
    const items = Array.from(event.currentTarget.querySelectorAll<HTMLElement>(focusable))
    if (items.length === 0) return
    const first = items[0]
    const last = items[items.length - 1]
    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault()
      last.focus()
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault()
      first.focus()
    }
  }

  return (
    <div className="admin-shell">
      <header className="admin-topbar">
        <Link to="/admin" className="brand">
          Medical Depot Admin
        </Link>
        {!isDesktop && (
          <button
            ref={menuButtonRef}
            type="button"
            className="admin-menu-button"
            aria-expanded={open}
            aria-controls={SIDEBAR_ID}
            onClick={() => setOpenedOn(open ? null : pathname)}
          >
            Menu
          </button>
        )}
      </header>

      <div className="admin-body">
        {open && <div className="admin-backdrop" data-testid="admin-backdrop" onClick={closeMenu} />}
        <aside
          id={SIDEBAR_ID}
          ref={sidebarRef}
          className="admin-sidebar"
          data-open={isDesktop ? undefined : open}
          // Closed on a narrow screen: out of the tab order and the accessibility tree. (From 900px up it is always shown.)
          hidden={!isDesktop && !open}
          onKeyDown={trapTab}
        >
          {!isDesktop && (
            <div className="admin-sidebar__head">
              <span className="admin-sidebar__title">Menu</span>
              <button type="button" className="admin-sidebar__close" onClick={closeMenu}>
                Close menu
              </button>
            </div>
          )}
          <nav
            aria-label="Admin"
            className="admin-nav"
            // Choosing a destination closes the drawer, even when it is the page already open (no route change then).
            onClick={(event) => {
              if (event.target instanceof Element && event.target.closest('a')) closeMenu()
            }}
          >
            <ul className="admin-nav__list">
              {hasRole('Owner', 'Investor') && (
                <li>
                  <NavLink to="/admin/dashboard">Dashboard</NavLink>
                </li>
              )}
              {hasRole('Owner', 'Staff') && (
                <li>
                  <NavLink to="/admin/products">Products</NavLink>
                </li>
              )}
              {hasRole('Owner', 'Staff') && (
                <li>
                  <NavLink to="/admin/inquiries">Inquiries</NavLink>
                </li>
              )}
              {hasRole('Owner') && (
                <li>
                  <NavLink to="/admin/users">Users</NavLink>
                </li>
              )}
              {hasRole('Owner') && (
                <li>
                  <NavLink to="/admin/system-config">System Config</NavLink>
                </li>
              )}
            </ul>
            <hr className="admin-nav__divider" />
            <ul className="admin-nav__list">
              <li>
                <Link to="/">View shop</Link>
              </li>
            </ul>
            <div className="admin-user">
              {user && (
                <>
                  <p className="admin-user__name">{user.fullName}</p>
                  <p className="admin-user__role">{user.roles.join(', ')}</p>
                </>
              )}
              <button
                type="button"
                className="admin-user__signout"
                onClick={() => {
                  logout()
                  navigate('/admin/login')
                }}
              >
                Sign out
              </button>
            </div>
          </nav>
        </aside>

        <main className="container page admin-content">
          <Outlet />
        </main>
      </div>
    </div>
  )
}
