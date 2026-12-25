import { NavLink, useLocation } from 'react-router-dom'
import type { MouseEvent } from 'react'
import { useGlide } from '@/shared/lib/useGlide'

/** The tab that was just left by a click, for the underline of the tabs on the next page. Read once. */
let leftTab: string | null = null
function takeLeftTab() {
  const left = leftTab
  leftTab = null
  return left
}

/** The two screens of the Purchasing module. */
export function PurchasingTabs() {
  const { pathname } = useLocation()
  const tabs = useGlide<HTMLElement>(pathname, takeLeftTab)

  function leave(event: MouseEvent<HTMLAnchorElement>) {
    // With a modifier key the other tab opens in a new window, and this page stays.
    const stays = event.ctrlKey || event.metaKey || event.shiftKey || event.altKey
    if (!stays && event.currentTarget.getAttribute('href') !== pathname) leftTab = pathname
  }

  return (
    <nav ref={tabs} className="tabs glide" aria-label="Purchasing">
      <NavLink to="/admin/purchasing" end onClick={leave}>
        Orders
      </NavLink>
      <NavLink to="/admin/purchasing/suppliers" onClick={leave}>
        Suppliers
      </NavLink>
    </nav>
  )
}
