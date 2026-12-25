import { Route, Routes } from 'react-router-dom'
import { LoginPage, NoAccessPage, ProtectedRoute } from '@/features/auth'
import { AdminLayout } from './layouts/AdminLayout'
import { AdminLoading } from './layouts/AdminLoading'
import { PublicLayout } from './layouts/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { AdminHome } from './pages/AdminHome'
import { DashboardPage } from '@/features/dashboard'
import { InquiriesPage } from '@/features/inquiries'
import { ProductFormPage, ProductsPage } from '@/features/products'
import { OrderFormPage, OrderPage, OrdersPage, SuppliersPage } from '@/features/purchasing'
import { AuditLogPage } from '@/features/audit'
import { ReportsPage } from '@/features/reports'
import { RolesPage } from '@/features/roles'
import { CashCountPage, NewSalePage, SalePage, SalesPage } from '@/features/sales'
import { SystemConfigPage } from '@/features/settings'
import { UsersPage } from '@/features/users'
import { CatalogPage, ProductDetailPage } from '@/features/catalog'
import { InquiryPage } from '@/features/inquiry-cart'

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

      <Route path="admin" element={<ProtectedRoute loading={<AdminLoading />} />}>
        <Route element={<AdminLayout />}>
          <Route index element={<AdminHome />} />
          <Route path="no-access" element={<NoAccessPage />} />
          <Route element={<ProtectedRoute permission="products" />}>
            <Route path="products" element={<ProductsPage />} />
            <Route path="products/new" element={<ProductFormPage />} />
            <Route path="products/:id" element={<ProductFormPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="purchasing" />}>
            <Route path="purchasing" element={<OrdersPage />} />
            <Route path="purchasing/suppliers" element={<SuppliersPage />} />
            <Route path="purchasing/orders/new" element={<OrderFormPage />} />
            <Route path="purchasing/orders/:id" element={<OrderPage />} />
            <Route path="purchasing/orders/:id/edit" element={<OrderFormPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="inquiries" />}>
            <Route path="inquiries" element={<InquiriesPage />} />
          </Route>
          <Route element={<ProtectedRoute permission="record_sales" />}>
            <Route path="sales" element={<SalesPage />} />
            <Route path="sales/new" element={<NewSalePage />} />
            <Route path="sales/cash-count" element={<CashCountPage />} />
            <Route path="sales/:id" element={<SalePage />} />
          </Route>
          <Route element={<ProtectedRoute permission="reports" />}>
            <Route path="reports" element={<ReportsPage />} />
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
          <Route element={<ProtectedRoute permission="audit" />}>
            <Route path="audit" element={<AuditLogPage />} />
          </Route>
        </Route>
      </Route>
    </Routes>
  )
}
