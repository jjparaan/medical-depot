import { keepPreviousData, useQuery } from '@tanstack/react-query'
import type { RefObject } from 'react'
import { Field } from './Field'
import { useDebouncedSearch } from '@/shared/lib/useDebouncedSearch'

interface ProductPickerProps<T> {
  /** The query key of the results; the search term is added to it. */
  queryKey: string[]
  search: (term: string) => Promise<T[]>
  /** What to show beside a product's name, e.g. its SKU and price. */
  describe: (product: T) => string
  /** Products already chosen: shown, but not to be added again. */
  taken: string[]
  takenLabel: string
  onPick: (product: T) => void
  error?: string
  /** The search box, so that the form can send focus to it. */
  inputRef: RefObject<HTMLInputElement | null>
  /** While the form is being sent: nothing can be searched or added. */
  readOnly?: boolean
}

/** A search box for the products a line can be for; choosing a result adds it and clears the box. */
export function ProductPicker<T extends { id: string; name: string }>({
  queryKey,
  search,
  describe,
  taken,
  takenLabel,
  onPick,
  error,
  inputRef,
  readOnly = false,
}: ProductPickerProps<T>) {
  const { input, setInput, term, clear } = useDebouncedSearch()

  const options = useQuery({
    queryKey: [...queryKey, term],
    queryFn: () => search(term),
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
          readOnly={readOnly}
          value={input}
          onChange={(event) => setInput(event.target.value)}
          // Enter here searches; it must not save the form around it.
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
                  disabled={added || readOnly}
                  onClick={() => {
                    onPick(product)
                    clear()
                    // The button just clicked goes away with the results; typing the next product is what comes next.
                    inputRef.current?.focus()
                  }}
                >
                  <strong>{product.name}</strong>
                  <span className="muted">{describe(product)}</span>
                  {added && <span className="badge">{takenLabel}</span>}
                </button>
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
