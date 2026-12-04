import { Route, Routes } from 'react-router-dom'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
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
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
