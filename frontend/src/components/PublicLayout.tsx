import { Link, NavLink, Outlet } from 'react-router-dom'

export function PublicLayout() {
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
            <NavLink to="/inquiry">Inquiry list</NavLink>
            <NavLink to="/admin">Staff</NavLink>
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
