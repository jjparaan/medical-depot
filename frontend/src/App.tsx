import { Route, Routes } from 'react-router-dom'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { CatalogPage } from './pages/public/CatalogPage'

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route index element={<CatalogPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
