import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { notificationsApi } from './api'
import { notificationLink, notificationText } from './format'
import type { NotificationItem, NotificationKey, Notifications } from './types'

const PANEL_ID = 'notifications-panel'
const NOTIFICATIONS_KEY = ['admin', 'notifications']

/** The bell icon (icon only: the button's aria-label names it). */
const BellIcon = () => (
  <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" focusable="false">
    <path d="M6 9a6 6 0 0 1 12 0c0 5 2 6 2 6H4s2-1 2-6M10 19a2 2 0 0 0 4 0" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" fill="none" />
  </svg>
)

/** A slashed eye for the empty panel (decoration: the text next to it says it). */
const EyeOffIcon = () => (
  <svg className="bell__empty-icon" viewBox="0 0 24 24" width="32" height="32" aria-hidden="true" focusable="false">
    <path
      d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19m-6.72-1.07a3 3 0 1 1-4.24-4.24M1 1l22 22"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      fill="none"
    />
  </svg>
)

const sameItem = (item: NotificationItem, key: NotificationKey) => item.kind === key.kind && item.subjectId === key.subjectId

/** The list as the server will answer once one item is read, so the row and the badge change before it does. */
function withRead(data: Notifications, key: NotificationKey): Notifications {
  const target = data.items.find((item) => sameItem(item, key))
  if (!target || target.read) return data
  return {
    ...data,
    unreadCount: Math.max(0, data.unreadCount - 1),
    items: data.items.map((item) => (item === target ? { ...item, read: true } : item)),
  }
}

const withAllRead = (data: Notifications): Notifications => ({
  ...data,
  unreadCount: 0,
  items: data.items.map((item) => (item.read ? item : { ...item, read: true })),
})

/**
 * The top bar's bell: one notification per new inquiry, expired or expiring lot, low-stock product and due follow-up the user may open,
 * unread ones shaded and counted on the badge. Clicking a row marks it read and follows its link; Mark all as read marks the rest.
 */
export function NotificationBell() {
  const { can } = useAuth()
  const allowed = can('products') || can('inquiries')
  const [open, setOpen] = useState(false)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const rootRef = useRef<HTMLDivElement>(null)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const queryClient = useQueryClient()
  const query = useQuery({
    queryKey: NOTIFICATIONS_KEY,
    queryFn: notificationsApi.get,
    enabled: allowed,
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  })

  // Both writes change the cached list first (a refetch in flight would overwrite it, so it is cancelled), then sync with the
  // server whether the call worked or not.
  const change = async (next: (data: Notifications) => Notifications) => {
    await queryClient.cancelQueries({ queryKey: NOTIFICATIONS_KEY })
    queryClient.setQueryData<Notifications>(NOTIFICATIONS_KEY, (current) => (current ? next(current) : current))
  }
  const sync = () => queryClient.invalidateQueries({ queryKey: NOTIFICATIONS_KEY })
  const markRead = useMutation({
    mutationFn: (key: NotificationKey) => notificationsApi.markRead([key]),
    onMutate: (key) => change((data) => withRead(data, key)),
    onSettled: sync,
  })
  const markAllRead = useMutation({
    mutationFn: () => notificationsApi.markAllRead(),
    onMutate: () => change(withAllRead),
    onSettled: sync,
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
  const { items, unreadCount, totalCount } = data

  // Mark all disables itself as it works, which would drop focus to the page: it moves to the panel's heading first.
  function markAll() {
    headingRef.current?.focus()
    markAllRead.mutate()
  }

  function follow(item: NotificationItem) {
    if (!item.read) markRead.mutate({ kind: item.kind, subjectId: item.subjectId })
    // The inquiry may have arrived after the Inquiries page last loaded, and that page may be the one on screen.
    if (item.kind === 'new-inquiry') void queryClient.invalidateQueries({ queryKey: ['admin', 'inquiries'] })
    setOpen(false)
  }

  return (
    <div className="bell" ref={rootRef}>
      <button
        ref={buttonRef}
        type="button"
        className="bell__button"
        aria-expanded={open}
        aria-controls={PANEL_ID}
        aria-label={unreadCount > 0 ? `Notifications, ${unreadCount} unread` : 'Notifications'}
        title="Notifications"
        onClick={() => setOpen((current) => !current)}
      >
        <BellIcon />
        {unreadCount > 0 && (
          <span className="bell__badge" aria-hidden="true">
            {unreadCount > 99 ? '99+' : unreadCount}
          </span>
        )}
      </button>
      {open && (
        <div id={PANEL_ID} className="bell__panel" role="region" aria-label="Notifications">
          <div className="bell__head">
            <h2 className="bell__title" ref={headingRef} tabIndex={-1}>Notifications</h2>
            <button type="button" className="bell__mark-all" disabled={unreadCount === 0 || markAllRead.isPending} onClick={markAll}>
              Mark all as read
            </button>
          </div>
          {items.length === 0 ? (
            <div className="bell__empty">
              <EyeOffIcon />
              <p>No new notifications</p>
            </div>
          ) : (
            <ul className="bell__list">
              {items.map((item) => (
                <li key={`${item.kind}:${item.subjectId}`} className={item.read ? 'bell__item' : 'bell__item bell__item--unread'}>
                  <Link to={notificationLink(item)} className="bell__link" onClick={() => follow(item)}>
                    <span className="bell__dot" aria-hidden="true" />
                    <span>
                      {notificationText(item)}
                      {/* Shading is not the only cue: screen readers hear it too. */}
                      {!item.read && <span className="sr-only"> (unread)</span>}
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
          {totalCount > items.length && <p className="muted bell__more">{`Showing the first ${items.length} of ${totalCount}`}</p>}
        </div>
      )}
    </div>
  )
}
