import { useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { flushSync } from 'react-dom'
import { storeInfoQuery } from '@/features/sales'
import { formatDateTime } from '@/shared/lib/format'

export function PrintButton() {
  return (
    <div className="row row--end">
      <button type="button" className="btn" onClick={() => window.print()}>
        Print / Save as PDF
      </button>
    </div>
  )
}

/** Heads the printed page only (see global.css). Without a store name, or when it cannot be read, that line is left out. */
export function PrintHeader({ dates }: { dates: string }) {
  const store = useQuery({ ...storeInfoQuery, retry: false }).data
  const [printedAt, setPrintedAt] = useState(() => new Date().toISOString())

  // The page may have been open for hours, and Ctrl+P prints it too: take the time when the browser starts printing.
  useEffect(() => {
    const stamp = () => flushSync(() => setPrintedAt(new Date().toISOString()))
    window.addEventListener('beforeprint', stamp)
    return () => window.removeEventListener('beforeprint', stamp)
  }, [])

  return (
    <div className="print-only">
      {store?.storeName && <p className="daily-report__store">{store.storeName}</p>}
      <p className="daily-report__title">Daily sales</p>
      <p>{dates}</p>
      <p>Printed {formatDateTime(printedAt)}</p>
    </div>
  )
}
