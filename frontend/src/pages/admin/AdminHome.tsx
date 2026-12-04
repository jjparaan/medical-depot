import { Link } from 'react-router-dom'
import type { Role } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'

const sections: { to: string; label: string; text: string; roles: Role[] }[] = [
  { to: '/admin/dashboard', label: 'Dashboard', text: 'Inventory value, stock health and open inquiries.', roles: ['Owner', 'Investor'] },
  { to: '/admin/products', label: 'Products', text: 'Maintain the catalogue and record stock movements.', roles: ['Owner', 'Staff'] },
  { to: '/admin/inquiries', label: 'Inquiries', text: 'Follow up on customer inquiries.', roles: ['Owner', 'Staff'] },
  { to: '/admin/users', label: 'Users', text: 'Add staff and investor accounts.', roles: ['Owner'] },
]

export function AdminHome() {
  const { user, hasRole } = useAuth()

  return (
    <div className="stack">
      <h1>{`Welcome, ${user?.fullName ?? ''}`}</h1>
      <ul className="stack">
        {sections
          .filter((section) => hasRole(...section.roles))
          .map((section) => (
            <li key={section.to}>
              <Link to={section.to} className="card stack" style={{ display: 'block', textDecoration: 'none', color: 'inherit' }}>
                <strong>{section.label}</strong>
                <span className="muted"> — {section.text}</span>
              </Link>
            </li>
          ))}
      </ul>
    </div>
  )
}
