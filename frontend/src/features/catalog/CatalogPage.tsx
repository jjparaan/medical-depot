import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { catalogApi } from './api'
import type { ProductType } from '@/shared/api/types'
import { Pagination } from '@/shared/components/Pagination'
import { useGlide } from '@/shared/lib/useGlide'
import { ProductCard } from './ProductCard'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

export function CatalogPage() {
  const [params, setParams] = useSearchParams()
  const q = params.get('q') ?? ''
  const categoryId = params.get('category') ?? ''
  const type = params.get('type') ?? ''
  const page = Math.max(1, Number(params.get('page')) || 1)
  const [search, setSearch] = useState(q)
  const chips = useGlide<HTMLDivElement>(categoryId)

  const categories = useQuery({ queryKey: ['catalog', 'categories'], queryFn: catalogApi.categories })
  const products = useQuery({
    queryKey: ['catalog', 'products', q, categoryId, type, page],
    queryFn: () => catalogApi.products({ q, categoryId, type: (type || undefined) as ProductType | undefined, page }),
    placeholderData: keepPreviousData,
  })

  function update(changes: Record<string, string | null>) {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('page' in changes)) next.delete('page') // any filter change returns to page 1
    setParams(next)
  }

  function onSearch(event: FormEvent) {
    event.preventDefault()
    update({ q: search.trim() || null })
  }

  const reveal = useReveal(products.isPending)

  return (
    <div className="stack">
      <h1>Medicines &amp; medical equipment</h1>

      {/* Search and Type share one row (Type drops below on a narrow screen), sized like the other modules' filters. */}
      <div className="filters">
        <form role="search" className="row row--end" style={{ flex: '1 1 22rem' }} onSubmit={onSearch}>
          <div className="field" style={{ flex: '1 1 14rem' }}>
            <label htmlFor="catalog-search">Search products</label>
            <input
              id="catalog-search"
              type="search"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
              placeholder="Name, generic name or brand"
            />
          </div>
          <button type="submit" className="btn btn-primary">
            Search
          </button>
        </form>

        <div className="field filters__select">
          <label htmlFor="catalog-type">Type</label>
          <select id="catalog-type" value={type} onChange={(event) => update({ type: event.target.value || null })}>
            <option value="">All types</option>
            <option value="Pharmacy">Medicines</option>
            <option value="MedicalEquipment">Medical equipment</option>
          </select>
        </div>
      </div>

      <div ref={chips} className="chips glide" role="group" aria-label="Categories">
        <button type="button" className="chip" aria-pressed={!categoryId} onClick={() => update({ category: null })}>
          All
        </button>
        {categories.data?.map((category) => (
          <button
            key={category.id}
            type="button"
            className="chip"
            aria-pressed={categoryId === category.id}
            onClick={() => update({ category: category.id })}
          >
            {category.name}
          </button>
        ))}
      </div>

      {products.isPending && <Loading label="Loading products…" shape="products" />}
      {products.isError && (
        <div role="alert" className="alert alert--error">
          Could not load products. Please try again.
        </div>
      )}
      {products.data && products.data.items.length === 0 && <p>No products found.</p>}
      {products.data && products.data.items.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          <ul className="grid" aria-label="Products">
            {products.data.items.map((product) => (
              <li key={product.id}>
                <ProductCard product={product} />
              </li>
            ))}
          </ul>
          <Pagination
            page={page}
            pageSize={products.data.pageSize}
            total={products.data.total}
            onChange={(next) => update({ page: String(next) })}
          />
        </div>
      )}
    </div>
  )
}
