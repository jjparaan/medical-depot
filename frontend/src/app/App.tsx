import { Route, Routes } from 'react-router-dom'
import { ProtectedRoute } from '../auth/ProtectedRoute'
import { AdminLayout } from './layouts/AdminLayout'
import { PublicLayout } from './layouts/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { AdminHome } from './pages/AdminHome'
import { DashboardPage } from '../pages/admin/DashboardPage'
import { InquiriesPage } from '../pages/admin/InquiriesPage'
import { LoginPage } from '../pages/admin/LoginPage'
import { NoAccessPage } from '../pages/admin/NoAccessPage'
import { ProductFormPage } from '../pages/admin/ProductFormPage'
import { ProductsPage } from '../pages/admin/ProductsPage'
import { RolesPage } from '../pages/admin/RolesPage'
import { SystemConfigPage } from '../pages/admin/SystemConfigPage'
import { UsersPage } from '../pages/admin/UsersPage'
import { CatalogPage } from '../pages/public/CatalogPage'
import { InquiryPage } from '../pages/public/InquiryPage'
import { ProductDetailPage } from '../pages/public/ProductDetailPage'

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
          <Route path="no-access" element={<NoAccessPage />} />
          <Route element={<ProtectedRoute permission="products" />}>
            <Route path="products" element={<ProductsPage />} />
            <Route path="products/new" element={<ProductFormPage />} />
            <Route path="products/:id" element={<ProductFormPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="inquiries" />}>
            <Route path="inquiries" element={<InquiriesPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="dashboard" />}>
            <Route path="dashboard" element={<DashboardPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="users" />}>
            <Route path="users" element={<UsersPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="system_config" />}>
            <Route path="system-config" element={<SystemConfigPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="roles" />}>
            <Route path="roles" element={<RolesPage />} />
          </Route>
        </Route>
      </Route>
    </Routes>
  )
}
