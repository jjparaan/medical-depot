import { Link } from 'react-router-dom'
import type { CatalogProduct } from '../api/types'
import { formatMoney } from '@/shared/lib/format'

export function ProductCard({ product }: { product: CatalogProduct }) {
  return (
    <Link to={`/products/${product.slug}`} className="card product-card">
      <div className="product-card__image">
        {product.imageUrl ? (
          <img src={product.imageUrl} alt="" loading="lazy" />
        ) : (
          <span aria-hidden="true">No image</span>
        )}
      </div>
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
