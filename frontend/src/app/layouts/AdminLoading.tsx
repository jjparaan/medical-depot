import { useMediaQuery } from '@/shared/lib/useMediaQuery'
import { useSlow } from '@/shared/lib/useSlow'
import { DESKTOP_QUERY } from './desktopQuery'

const MENU_LINES = 5

/**
 * The admin area while the sign-in is checked, after a refresh: the top bar and the empty sidebar stand where the real ones
 * come. When the check takes a moment, grey lines take the place of the menu and the page's title. No more than that: which
 * page comes, and which menu items, is not known yet.
 */
export function AdminLoading() {
  const shown = useSlow(true)
  const isDesktop = useMediaQuery(DESKTOP_QUERY)
  return (
    <div className="admin-shell">
      <p role="status" className="sr-only">
        Loading…
      </p>
      <div className="admin-topbar">
        <span className="brand">Medical Depot Admin</span>
      </div>
      <div className="admin-body" aria-hidden="true">
        {isDesktop && (
          <div className="admin-sidebar">
            {shown && (
              <div className="admin-nav skeleton">
                {Array.from({ length: MENU_LINES }, (_, line) => (
                  <span key={line} className="skeleton__menu">
                    <span className="skeleton__line skeleton__line--text" />
                  </span>
                ))}
              </div>
            )}
          </div>
        )}
        <div className="container page admin-content">
          {shown && <span className="skeleton skeleton__line skeleton__line--heading" />}
        </div>
      </div>
    </div>
  )
}
