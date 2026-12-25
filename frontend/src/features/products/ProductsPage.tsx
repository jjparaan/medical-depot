import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { productsApi } from './api'
import { ToggleField } from '@/shared/components/Field'
import { FilterBar, SelectFilter, TextFilter } from '@/shared/components/FilterBar'
import { Pagination } from '@/shared/components/Pagination'
import { SortSelect } from '@/shared/components/SortSelect'
import { formatMoney } from '@/shared/lib/format'
import { sortParams, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { useDebouncedSearch } from '@/shared/lib/useDebouncedSearch'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

/** The keys are the names the API sorts by. The list is cards, so it has a dropdown and no column headers. */
type SortKey = 'name' | 'sku' | 'category' | 'price' | 'stock'

const columns: SortColumn<SortKey>[] = [
  { key: 'name', label: 'Name' },
  { key: 'sku', label: 'SKU' },
  { key: 'category', label: 'Category' },
  { key: 'price', label: 'Price' },
  { key: 'stock', label: 'Stock on hand' },
]
const byName: Sort<SortKey> = { by: 'name', dir: 'asc' }

export function ProductsPage() {
  const [categoryId, setCategoryId] = useState('')
  const [page, setPage] = useState(1)
  const [sort, setSort] = useState(byName)
  const { input, setInput, term } = useDebouncedSearch(() => setPage(1))
  // The two stock filters live in the URL so links (the dashboard, the expiry bell) can open the page already filtered.
  const [params, setParams] = useSearchParams()
  const lowStockOnly = params.get('lowStock') === '1'
  const expiryParam = params.get('expiry')
  const expiry = expiryParam === 'expired' || expiryParam === 'soon' ? expiryParam : ''

  // A link can change a filter while the page is open on a later page; start the new view from page 1.
  const filterKey = `${lowStockOnly}|${expiry}`
  const [seenFilters, setSeenFilters] = useState(filterKey)
  if (seenFilters !== filterKey) {
    setSeenFilters(filterKey)
    setPage(1)
  }

  function setFilter(key: 'lowStock' | 'expiry', value: string | null) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next, { replace: true })
    setPage(1)
  }

  const categories = useQuery({ queryKey: ['admin', 'categories'], queryFn: productsApi.categories })
  const products = useQuery({
    queryKey: ['admin', 'products', term, categoryId, lowStockOnly, expiry, page, sort],
    queryFn: () => productsApi.products({ search: term, categoryId, lowStockOnly, expiry: expiry || undefined, page, ...sortParams(sort, byName) }),
    placeholderData: keepPreviousData,
  })

  const reveal = useReveal(products.isPending)

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Products</h1>
        <Link to="/admin/products/new" className="btn btn-primary">
          New product
        </Link>
      </div>

      <FilterBar label="Filter products">
        <TextFilter
          id="product-search"
          label="Search products"
          placeholder="Name, SKU or generic name"
          value={input}
          onChange={setInput}
        />
        <SelectFilter
          id="product-category"
          label="Category"
          value={categoryId}
          onChange={(id) => {
            setCategoryId(id)
            setPage(1)
          }}
          options={[
            { value: '', label: 'All categories' },
            ...(categories.data ?? []).map((category) => ({ value: category.id, label: category.name })),
          ]}
        />
        <SelectFilter
          id="product-expiry"
          label="Expiry"
          value={expiry}
          onChange={(value) => setFilter('expiry', value || null)}
          options={[
            { value: '', label: 'Any' },
            { value: 'expired', label: 'Expired' },
            { value: 'soon', label: 'Expiring soon' },
          ]}
        />
        <ToggleField
          id="low-stock-only"
          label="Low stock only"
          checked={lowStockOnly}
          onChange={(checked) => setFilter('lowStock', checked ? '1' : null)}
        />
        <SortSelect
          id="product-sort"
          columns={columns}
          sort={sort}
          onSort={(next) => {
            setSort(next)
            setPage(1)
          }}
        />
      </FilterBar>

      {products.isPending && <Loading label="Loading products…" shape="cards" />}
      {products.isError && (
        <div role="alert" className="alert alert--error">
          Could not load products. Please try again.
        </div>
      )}
      {products.data && products.data.items.length === 0 && <p>No products found.</p>}
      {products.data && products.data.items.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          <ul className="list-grid" aria-label="Products">
            {products.data.items.map((product) => {
              const low = product.stockOnHand <= product.reorderLevel
              return (
                <li key={product.id} className="card stack">
                  <div className="row row--between">
                    <Link to={`/admin/products/${product.id}`} className="tap-link">
                      <strong>{product.name}</strong>
                    </Link>
                    <span className="price">{formatMoney(product.price)}</span>
                  </div>
                  <span className="muted">
                    {product.sku} · {product.categoryName}
                  </span>
                  <span className="row">
                    <span className={`badge ${low ? 'badge--bad' : 'badge--good'}`}>
                      {low ? `Low stock: ${product.stockOnHand}` : `${product.stockOnHand} in stock`}
                    </span>
                    {!product.isPublished && <span className="badge">Hidden</span>}
                    {product.isPrescriptionOnly && <span className="badge badge--rx">Rx</span>}
                  </span>
                </li>
              )
            })}
          </ul>
          <Pagination
            page={page}
            pageSize={products.data.pageSize}
            total={products.data.total}
            onChange={setPage}
          />
        </div>
      )}
    </div>
  )
}
