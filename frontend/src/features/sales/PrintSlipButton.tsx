import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { createPortal } from 'react-dom'
import { storeInfoQuery } from './discount'
import { SaleSlip } from './SaleSlip'
import type { Sale, StoreInfo } from './types'
import { notify } from '@/shared/lib/notify'

/** Prints the sale's slip, with the store details as they are now. */
export function PrintSlipButton({ sale }: { sale: Sale }) {
  const queryClient = useQueryClient()
  // Set for one printing: the store details the slip carries.
  const [store, setStore] = useState<StoreInfo | null>(null)
  const [loading, setLoading] = useState(false)

  useEffect(() => {
    if (!store) return
    // Not removed as soon as print() returns: on some phones it returns before the page has been read.
    const done = () => setStore(null)
    window.addEventListener('afterprint', done)
    window.print()
    return () => window.removeEventListener('afterprint', done)
  }, [store])

  async function print() {
    setLoading(true)
    try {
      // A new object each time, so that pressing again prints again even when no `afterprint` came.
      // `networkMode`: offline, this fails at once instead of waiting.
      setStore({ ...(await queryClient.fetchQuery<StoreInfo>({ ...storeInfoQuery, retry: false, networkMode: 'always' })) })
    } catch {
      notify.error('Could not load the store details. Please try again.')
    } finally {
      setLoading(false)
    }
  }

  return (
    <>
      <button type="button" className="btn" disabled={loading} onClick={() => void print()}>
        Print slip
      </button>
      {store && createPortal(<SaleSlip sale={sale} store={store} />, document.body)}
    </>
  )
}
