import type { ReactNode } from 'react'
import type { UseQueryResult } from '@tanstack/react-query'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

interface Props<T> {
  /** Used to link the heading to the region. */
  id: string
  title: string
  intro?: string
  query: UseQueryResult<T>
  isEmpty: (data: T) => boolean
  emptyText: string
  /** Leave out for a section with nothing to export. */
  onExport?: (data: T) => void
  exportLabel?: string
  children: (data: T) => ReactNode
}

/**
 * One report's card: heading, what it means, and exactly one of loading, error (with Retry), empty or the content.
 * Each report owns its query, so one failing report never blanks the page.
 */
export function ReportSection<T>({ id, title, intro, query, isEmpty, emptyText, onExport, exportLabel = 'Export CSV', children }: Props<T>) {
  const headingId = `${id}-heading`
  const data = query.isSuccess ? query.data : undefined
  const exportable = data !== undefined && !isEmpty(data)

  const reveal = useReveal(query.isPending)

  return (
    <section aria-labelledby={headingId} className="card stack report">
      <div className="row row--between">
        <h2 id={headingId}>{title}</h2>
        {onExport && exportable && (
          <button type="button" className="btn" onClick={() => onExport(data)}>
            {exportLabel}
          </button>
        )}
      </div>
      {intro && <p className="muted">{intro}</p>}
      {query.isPending ? (
        <Loading label="Loading…" shape="table" />
      ) : query.isError ? (
        <div role="alert" className="alert alert--error stack">
          <p>Could not load this report.</p>
          <button type="button" className="btn" onClick={() => void query.refetch()}>
            Retry
          </button>
        </div>
      ) : isEmpty(query.data) ? (
        <p>{emptyText}</p>
      ) : (
        <div className={reveal ? 'stack reveal' : 'stack'}>{children(query.data)}</div>
      )}
    </section>
  )
}
