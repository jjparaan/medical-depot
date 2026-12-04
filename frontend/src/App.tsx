import { Route, Routes } from 'react-router-dom'
import { ProtectedRoute } from './auth/ProtectedRoute'
import { AdminLayout } from './components/AdminLayout'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { AdminHome } from './pages/admin/AdminHome'
import { LoginPage } from './pages/admin/LoginPage'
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
          {/* Section routes (dashboard, products, inquiries, users) are added by Tasks 15-19. */}
        </Route>
      </Route>
    </Routes>
  )
}
