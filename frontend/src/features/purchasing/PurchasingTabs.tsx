import { NavLink } from 'react-router-dom'

/** The two screens of the Purchasing module. */
export function PurchasingTabs() {
  return (
    <nav className="tabs" aria-label="Purchasing">
      <NavLink to="/admin/purchasing" end>
        Orders
      </NavLink>
      <NavLink to="/admin/purchasing/suppliers">
        Suppliers
      </NavLink>
    </nav>
  )
}
