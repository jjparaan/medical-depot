import { NavLink } from 'react-router-dom'

/** The two screens of the Purchasing module. */
export function PurchasingTabs() {
  return (
    <nav className="chips tabs" aria-label="Purchasing">
      <NavLink to="/admin/purchasing" end className="chip">
        Orders
      </NavLink>
      <NavLink to="/admin/purchasing/suppliers" className="chip">
        Suppliers
      </NavLink>
    </nav>
  )
}
