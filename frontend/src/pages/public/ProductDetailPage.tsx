import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { catalogApi } from '../../api/catalog'
import { ApiError } from '@/shared/api/client'
import { useInquiryCart } from '../../inquiry/InquiryCartContext'
import { formatMoney } from '@/shared/lib/format'

export function ProductDetailPage() {
  const { slug = '' } = useParams()
  const cart = useInquiryCart()
  const [quantity, setQuantity] = useState('1')
  const [added, setAdded] = useState(false)
  const query = useQuery({ queryKey: ['catalog', 'product', slug], queryFn: () => catalogApi.product(slug) })

  if (query.isPending) return <p role="status">Loading product…</p>

  if (query.isError) {
    if (query.error instanceof ApiError && query.error.status === 404) {
      return (
        <div className="stack">
          <h1>Product not found</h1>
          <p>It may have been removed or is no longer available.</p>
          <Link to="/" className="btn btn-primary">
            Back to products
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
    <div className="stack">
      <Link to="/" className="tap-link">
        ← All products
      </Link>
      <h1>{product.name}</h1>
      <div className="product-card__image" style={{ maxWidth: '20rem' }}>
        {product.imageUrl ? <img src={product.imageUrl} alt="" /> : <span aria-hidden="true">No image</span>}
      </div>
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
  )
}
