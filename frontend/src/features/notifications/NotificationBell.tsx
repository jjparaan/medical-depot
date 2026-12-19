import { useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { notificationsApi } from './api'

const PANEL_ID = 'notifications-panel'

/** The bell icon (icon only: the button's aria-label names it). */
const BellIcon = () => (
  <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false">
    <path d="M6 9a6 6 0 0 1 12 0c0 5 2 6 2 6H4s2-1 2-6M10 19a2 2 0 0 0 4 0" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" fill="none" />
  </svg>
)

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

interface Row {
  key: string
  to: string
  text: string
}

/**
 * The top bar's bell: one badge with the number of things that need attention (expired and expiring batches, low stock,
 * follow-ups due) and a panel that links to each filtered list. A group the server sends as null is not this user's to see.
 */
export function NotificationBell() {
  const { can } = useAuth()
  const allowed = can('products') || can('inquiries')
  const [open, setOpen] = useState(false)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const rootRef = useRef<HTMLDivElement>(null)
  const query = useQuery({
    queryKey: ['admin', 'notifications'],
    queryFn: notificationsApi.get,
    enabled: allowed,
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  })

  useEffect(() => {
    if (!open) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false)
        buttonRef.current?.focus()
      }
    }
    const onPointerDown = (event: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) setOpen(false)
    }
    document.addEventListener('keydown', onKeyDown)
    document.addEventListener('mousedown', onPointerDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.removeEventListener('mousedown', onPointerDown)
    }
  }, [open])

  const data = query.data
  if (!allowed || !data) return null
  const groups = [data.expired, data.expiringSoon, data.lowStock, data.followUpsDue]
  if (groups.every((group) => group === null)) return null

  const rows = [
    data.expired ? { key: 'expired', to: '/admin/products?expiry=expired', text: `${plural(data.expired, 'batch', 'batches')} expired` } : null,
    data.expiringSoon
      ? { key: 'soon', to: '/admin/products?expiry=soon', text: `${plural(data.expiringSoon, 'batch', 'batches')} expiring within ${data.expiryAlertDays} days` }
      : null,
    data.lowStock ? { key: 'low', to: '/admin/products?lowStock=1', text: `${plural(data.lowStock, 'product', 'products')} low on stock` } : null,
    data.followUpsDue ? { key: 'follow', to: '/admin/inquiries?followUp=due', text: `${plural(data.followUpsDue, 'follow-up', 'follow-ups')} due` } : null,
  ].filter((row): row is Row => row !== null)
  const total = groups.reduce<number>((sum, group) => sum + (group ?? 0), 0)

  return (
    <div className="bell" ref={rootRef}>
      <button
        ref={buttonRef}
        type="button"
        className="bell__button"
        aria-expanded={open}
        aria-controls={PANEL_ID}
        aria-label={total > 0 ? `Notifications, ${plural(total, 'alert', 'alerts')}` : 'Notifications'}
        title="Notifications"
        onClick={() => setOpen((current) => !current)}
      >
        <BellIcon />
        {total > 0 && (
          <span className="bell__badge" aria-hidden="true">
            {total > 99 ? '99+' : total}
          </span>
        )}
      </button>
      {open && (
        <div id={PANEL_ID} className="bell__panel" role="region" aria-label="Notifications">
          {rows.length === 0 ? (
            <p className="muted bell__empty">You&apos;re all caught up.</p>
          ) : (
            <ul className="bell__list">
              {rows.map((row) => (
                <li key={row.key}>
                  <Link to={row.to} className="tap-link bell__link" onClick={() => setOpen(false)}>
                    {row.text}
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </div>
  )
}
