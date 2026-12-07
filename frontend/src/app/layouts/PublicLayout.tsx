import { Link, NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../../auth/AuthContext'
import { useInquiryCart } from '../../inquiry/InquiryCartContext'

export function PublicLayout() {
  const { count } = useInquiryCart()
  const { user, loading } = useAuth()
  return (
    <>
      <header className="site-header">
        <div className="container site-header__inner">
          <Link to="/" className="brand">
            Medical Depot
          </Link>
          <nav aria-label="Main" className="site-nav">
            <NavLink to="/" end>
              Products
            </NavLink>
            <NavLink to="/inquiry">
              Inquiry list
              {count > 0 && <span className="badge">{count}</span>}
            </NavLink>
            {/* Wait for the session check so the link never flashes the wrong label; /admin sends each role to its own screen. */}
            {!loading && <NavLink to="/admin">{user ? 'Back to admin' : 'Sign in'}</NavLink>}
          </nav>
        </div>
      </header>
      <main className="container page">
        <Outlet />
      </main>
      <footer className="site-footer">
        <div className="container">
          <p>Prices include VAT. Prescription medicines require a valid prescription.</p>
        </div>
      </footer>
    </>
  )
}
