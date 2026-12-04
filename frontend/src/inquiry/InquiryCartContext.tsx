import { createContext, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import type { CatalogProduct } from '../api/types'

export interface CartLine {
  productId: string
  slug: string
  name: string
  price: number
  isPrescriptionOnly: boolean
  quantity: number
}

interface CartApi {
  lines: CartLine[]
  count: number
  add: (product: CatalogProduct, quantity?: number) => void
  setQuantity: (productId: string, quantity: number) => void
  remove: (productId: string) => void
  clear: () => void
}

const STORAGE_KEY = 'md.inquiry-cart'
const clamp = (quantity: number) => Math.min(999, Math.max(1, Math.floor(quantity) || 1))

function load(): CartLine[] {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')
    return Array.isArray(parsed) ? (parsed as CartLine[]) : []
  } catch {
    return []
  }
}

const CartContext = createContext<CartApi | null>(null)

export function InquiryCartProvider({ children }: { children: ReactNode }) {
  const [lines, setLines] = useState<CartLine[]>(load)

  useEffect(() => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(lines))
  }, [lines])

  const value = useMemo<CartApi>(
    () => ({
      lines,
      count: lines.reduce((total, l) => total + l.quantity, 0),
      add: (product, quantity = 1) =>
        setLines((current) => {
          const existing = current.find((l) => l.productId === product.id)
          if (existing) {
            return current.map((l) =>
              l.productId === product.id ? { ...l, quantity: clamp(l.quantity + quantity) } : l,
            )
          }
          return [
            ...current,
            {
              productId: product.id,
              slug: product.slug,
              name: product.name,
              price: product.price,
              isPrescriptionOnly: product.isPrescriptionOnly,
              quantity: clamp(quantity),
            },
          ]
        }),
      setQuantity: (productId, quantity) =>
        setLines((current) => current.map((l) => (l.productId === productId ? { ...l, quantity: clamp(quantity) } : l))),
      remove: (productId) => setLines((current) => current.filter((l) => l.productId !== productId)),
      clear: () => setLines([]),
    }),
    [lines],
  )

  return <CartContext.Provider value={value}>{children}</CartContext.Provider>
}

export function useInquiryCart(): CartApi {
  const context = useContext(CartContext)
  if (!context) throw new Error('useInquiryCart must be used inside <InquiryCartProvider>')
  return context
}
