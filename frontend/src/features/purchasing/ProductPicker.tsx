import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import type { RefObject } from 'react'
import { purchasingApi } from './api'
import type { ProductOption } from './types'
import { Field } from '@/shared/components/Field'
import { formatMoney } from '@/shared/lib/format'

const SEARCH_DEBOUNCE_MS = 300

interface ProductPickerProps {
  /** Products already on the order: shown, but not to be added again. */
  taken: string[]
  onPick: (product: ProductOption) => void
  error?: string
  /** The search box, so that the form can send focus to it. */
  inputRef: RefObject<HTMLInputElement | null>
}

/** A search box for the products an order line can be for; choosing a result adds it and clears the box. */
export function ProductPicker({ taken, onPick, error, inputRef }: ProductPickerProps) {
  const [input, setInput] = useState('')
  const [term, setTerm] = useState('')

  useEffect(() => {
    const timer = setTimeout(() => setTerm(input.trim()), SEARCH_DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [input])

  const options = useQuery({
    queryKey: ['admin', 'purchase-orders', 'product-options', term],
    queryFn: () => purchasingApi.productOptions(term),
    placeholderData: keepPreviousData,
    enabled: term !== '',
  })
  const open = input.trim() !== '' && term !== ''

  return (
    <div className="stack">
      <Field id="product-picker" label="Add a product" error={error}>
        <input
          ref={inputRef}
          id="product-picker"
          type="search"
          autoComplete="off"
          placeholder="Search name or SKU"
          value={input}
          onChange={(event) => setInput(event.target.value)}
          // Enter here searches; it must not save the order around it.
          onKeyDown={(event) => event.key === 'Enter' && event.preventDefault()}
        />
      </Field>
      {open && options.isError && (
        <p role="alert" className="field-error">
          Could not search products.
        </p>
      )}
      {open && options.data?.length === 0 && <p className="muted">No products match.</p>}
      {open && options.data && options.data.length > 0 && (
        <ul className="picker" aria-label="Matching products">
          {options.data.map((product) => {
            const added = taken.includes(product.id)
            return (
              <li key={product.id}>
                <button
                  type="button"
                  className="picker__option"
                  disabled={added}
                  onClick={() => {
                    onPick(product)
                    setInput('')
                    setTerm('')
                    // The button just clicked goes away with the results; typing the next product is what comes next.
                    inputRef.current?.focus()
                  }}
                >
                  <strong>{product.name}</strong>
                  <span className="muted">
                    {product.sku} · cost {formatMoney(product.costPrice)}
                  </span>
                  {added && <span className="badge">Already on the order</span>}
                </button>
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
