import { Link, useLocation } from 'react-router-dom'
import type { CatalogProduct } from './types'
import { formatMoney } from '@/shared/lib/format'
import { ProductImage } from './ProductImage'
import { backToResultsState } from './backToResults'

export function ProductCard({ product }: { product: CatalogProduct }) {
  const { search } = useLocation()
  return (
    // The product page reads the list's filters from here to offer "Back to results".
    <Link to={`/products/${product.slug}`} state={backToResultsState(search)} className="card product-card">
      <ProductImage
        name={product.name}
        categoryName={product.categoryName}
        productType={product.productType}
        imageUrl={product.imageUrl}
        decorative
      />
      <span className="product-card__name">{product.name}</span>
      {product.genericName && <span className="muted">{product.genericName}</span>}
      <span className="price">{formatMoney(product.price)}</span>
      <span className="row">
        {product.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
        <span className={`badge ${product.inStock ? 'badge--good' : 'badge--bad'}`}>
          {product.inStock ? 'In stock' : 'Out of stock'}
        </span>
      </span>
    </Link>
  )
}
