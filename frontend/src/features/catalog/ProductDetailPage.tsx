import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { catalogApi } from './api'
import { savedListSearch } from './backToResults'
import { ApiError } from '@/shared/api/client'
import { useInquiryCart } from '@/features/inquiry-cart'
import { formatMoney } from '@/shared/lib/format'
import { ProductImage } from './ProductImage'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

export function ProductDetailPage() {
  const { slug = '' } = useParams()
  const listSearch = savedListSearch(useLocation().state)
  const cart = useInquiryCart()
  const [quantity, setQuantity] = useState('1')
  const [added, setAdded] = useState(false)
  const query = useQuery({ queryKey: ['catalog', 'product', slug], queryFn: () => catalogApi.product(slug) })

  const reveal = useReveal(query.isPending)
  if (query.isPending) return <Loading label="Loading product…" shape="form" />

  if (query.isError) {
    if (query.error instanceof ApiError && query.error.status === 404) {
      return (
        <div className="stack">
          <h1>Product not found</h1>
          <p>It may have been removed or is no longer available.</p>
          <Link to={{ pathname: '/', search: listSearch ?? '' }} className="btn btn-primary">
            {listSearch ? 'Back to results' : 'Back to products'}
          </Link>
        </div>
      )
    }
    return (
      <div role="alert" className="alert alert--error">
        Could not load this product. Please try again.
      </div>
    )
  }

  const product = query.data

  function onAdd() {
    cart.add(product, Number(quantity) || 1)
    setAdded(true)
  }

  return (
    <div className={reveal ? 'stack reveal' : 'stack'}>
      <nav aria-label="Back" className="row">
        {listSearch && (
          <Link to={{ pathname: '/', search: listSearch }} className="tap-link">
            ← Back to results
          </Link>
        )}
        <Link to="/" className="tap-link">
          {listSearch ? 'All products' : '← All products'}
        </Link>
      </nav>
      <div className="product-detail">
        <div className="product-detail__media">
          <ProductImage
            name={product.name}
            categoryName={product.categoryName}
            productType={product.productType}
            imageUrl={product.imageUrl}
            decorative
          />
        </div>
        <div className="product-detail__info stack">
          <h1>{product.name}</h1>
      {product.genericName && <p className="muted">{product.genericName}</p>}
      <p className="muted">
        {product.categoryName}
        {product.manufacturer ? ` · ${product.manufacturer}` : ''}
      </p>
      <p className="price">{formatMoney(product.price)}</p>
      <p className="row">
        {product.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
        <span className={`badge ${product.inStock ? 'badge--good' : 'badge--bad'}`}>
          {product.inStock ? 'In stock' : 'Out of stock'}
        </span>
      </p>
      {product.description && <p>{product.description}</p>}

      {product.isPrescriptionOnly && (
        <div className="alert alert--info">
          This medicine requires a valid prescription. Please bring it when you collect your order.
        </div>
      )}
      {!product.inStock && (
        <div className="alert alert--info">
          Currently out of stock. You can still add it to your inquiry list and we will let you know when it is available.
        </div>
      )}

      <div className="row row--end">
        <div className="field">
          <label htmlFor="quantity">Quantity</label>
          <input
            id="quantity"
            type="number"
            min={1}
            max={999}
            inputMode="numeric"
            value={quantity}
            onChange={(event) => setQuantity(event.target.value)}
            style={{ width: '6rem' }}
          />
        </div>
        <button type="button" className="btn btn-primary" onClick={onAdd}>
          Add to inquiry list
        </button>
      </div>

      <p aria-live="polite">
        {added && (
          <>
            Added to your inquiry list. <Link to="/inquiry" className="tap-link">
              View list
            </Link>
          </>
        )}
      </p>
        </div>
      </div>
    </div>
  )
}
