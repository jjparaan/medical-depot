import { useSlow } from '@/shared/lib/useSlow'

export type LoadingShape = 'table' | 'cards' | 'list' | 'products' | 'stats' | 'form'

/** The layout classes are those of the real content, so the shapes take about its place at every width. */
const layouts: Record<LoadingShape, { group: string; item: string; items: number; lines: string[] }> = {
  table: { group: 'skeleton__table', item: 'skeleton__row', items: 6, lines: ['title', 'text', 'text', 'text'] },
  cards: { group: 'list-grid', item: 'card stack', items: 6, lines: ['title', 'text', 'text'] },
  list: { group: 'stack', item: 'card stack', items: 4, lines: ['title', 'text', 'text'] },
  products: { group: 'grid', item: 'card stack', items: 10, lines: ['image', 'title', 'text'] },
  stats: { group: 'grid grid--stats', item: 'card stack', items: 6, lines: ['text', 'title'] },
  form: { group: 'card stack', item: 'skeleton__field', items: 5, lines: ['text', 'input'] },
}

interface LoadingProps {
  /** What a screen reader says, e.g. "Loading products…". */
  label: string
  shape: LoadingShape
  /** How many rows, cards or fields, when the usual number does not fit. */
  items?: number
}

/** A first load: the words for a screen reader at once, and grey shapes for the eye when it takes a moment. */
export function Loading({ label, shape, items }: LoadingProps) {
  const shown = useSlow(true)
  const layout = layouts[shape]
  return (
    <div className="skeleton-area">
      <p role="status" className="sr-only">
        {label}
      </p>
      {shown && (
        <div className={`skeleton ${layout.group}`} aria-hidden="true">
          {Array.from({ length: items ?? layout.items }, (_, item) => (
            <div key={item} className={`skeleton__item ${layout.item}`}>
              {layout.lines.map((line, index) => (
                <span key={index} className={`skeleton__line skeleton__line--${line}`} />
              ))}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
