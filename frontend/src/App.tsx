import { Route, Routes } from 'react-router-dom'
import { financialRoles, ownerRoles, staffRoles } from './auth/access'
import { ProtectedRoute } from './auth/ProtectedRoute'
import { AdminLayout } from './components/AdminLayout'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { AdminHome } from './pages/admin/AdminHome'
import { DashboardPage } from './pages/admin/DashboardPage'
import { InquiriesPage } from './pages/admin/InquiriesPage'
import { LoginPage } from './pages/admin/LoginPage'
import { ProductFormPage } from './pages/admin/ProductFormPage'
import { ProductsPage } from './pages/admin/ProductsPage'
import { SystemConfigPage } from './pages/admin/SystemConfigPage'
import { UsersPage } from './pages/admin/UsersPage'
import { CatalogPage } from './pages/public/CatalogPage'
import { InquiryPage } from './pages/public/InquiryPage'
import { ProductDetailPage } from './pages/public/ProductDetailPage'

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route index element={<CatalogPage />} />
        <Route path="products/:slug" element={<ProductDetailPage />} />
        <Route path="inquiry" element={<InquiryPage />} />
        <Route path="admin/login" element={<LoginPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      <Route path="admin" element={<ProtectedRoute />}>
        <Route element={<AdminLayout />}>
          <Route index element={<AdminHome />} />
          <Route element={<ProtectedRoute roles={staffRoles} />}>
            <Route path="products" element={<ProductsPage />} />
            <Route path="products/new" element={<ProductFormPage />} />
            <Route path="products/:id" element={<ProductFormPage />} />
            <Route path="inquiries" element={<InquiriesPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={financialRoles} />}>
            <Route path="dashboard" element={<DashboardPage />} />
          </Route>
          <Route element={<ProtectedRoute roles={ownerRoles} />}>
            <Route path="users" element={<UsersPage />} />
            <Route path="system-config" element={<SystemConfigPage />} />
          </Route>
        </Route>
      </Route>
    </Routes>
  )
}
