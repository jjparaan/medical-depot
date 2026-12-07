import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

export function AdminLayout() {
  const { logout, hasRole } = useAuth()
  const navigate = useNavigate()

  return (
    <>
      <header className="site-header admin-bar">
        <div className="container site-header__inner">
          <Link to="/admin" className="brand">
            Medical Depot Admin
          </Link>
          <nav aria-label="Admin" className="site-nav">
            {hasRole('Owner', 'Investor') && <NavLink to="/admin/dashboard">Dashboard</NavLink>}
            {hasRole('Owner', 'Staff') && <NavLink to="/admin/products">Products</NavLink>}
            {hasRole('Owner', 'Staff') && <NavLink to="/admin/inquiries">Inquiries</NavLink>}
            {hasRole('Owner') && <NavLink to="/admin/users">Users</NavLink>}
            {hasRole('Owner') && <NavLink to="/admin/system-config">System Config</NavLink>}
            <Link to="/">View shop</Link>
            <button
              type="button"
              onClick={() => {
                logout()
                navigate('/admin/login')
              }}
            >
              Sign out
            </button>
          </nav>
        </div>
      </header>
      <main className="container page">
        <Outlet />
      </main>
    </>
  )
}
