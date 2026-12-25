import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { purchasingApi } from './api'
import { PurchasingTabs } from './PurchasingTabs'
import { SupplierModal } from './SupplierModal'
import type { Supplier } from './types'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { notify } from '@/shared/lib/notify'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

type SortKey = 'name' | 'contact' | 'phone' | 'email'

const columns: SortColumn<SortKey>[] = [
  { key: 'name', label: 'Name' },
  { key: 'contact', label: 'Contact person' },
  { key: 'phone', label: 'Phone' },
  { key: 'email', label: 'Email' },
]
const sortValues: Record<SortKey, (supplier: Supplier, index: number) => string | number | null> = {
  name: (_, index) => index, // the server lists suppliers by name
  contact: (supplier) => supplier.contactPerson,
  phone: (supplier) => supplier.phone,
  email: (supplier) => supplier.email,
}

export function SuppliersPage() {
  const queryClient = useQueryClient()
  // The dialog that is open: a new supplier, or the one being edited.
  const [dialog, setDialog] = useState<{ supplier?: Supplier } | null>(null)
  const [sort, setSort] = useState<Sort<SortKey>>({ by: 'name', dir: 'asc' })
  const opener = useRef<HTMLElement | null>(null)

  const suppliers = useQuery({ queryKey: ['admin', 'suppliers'], queryFn: purchasingApi.suppliers })

  const open = (button: HTMLElement, supplier?: Supplier) => {
    opener.current = button
    setDialog({ supplier })
  }

  const reveal = useReveal(suppliers.isPending)

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Purchasing</h1>
        <button type="button" className="btn btn-primary" onClick={(event) => open(event.currentTarget)}>
          Add supplier
        </button>
      </div>
      <PurchasingTabs />

      {suppliers.isPending && <Loading label="Loading suppliers…" shape="table" />}
      {suppliers.isError && (
        <div role="alert" className="alert alert--error">
          Could not load suppliers. Please try again.
        </div>
      )}
      {suppliers.data && suppliers.data.length === 0 && <p>No suppliers yet.</p>}
      {suppliers.data && suppliers.data.length > 0 && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          <SortSelect id="suppliers-sort" columns={columns} sort={sort} onSort={setSort} phoneOnly />
          <table className="users-table suppliers-table" aria-label="Suppliers">
            <thead>
              <tr>
                {columns.map((column) => (
                  <SortableHeader key={column.key} column={column} sort={sort} onSort={setSort} />
                ))}
                <th scope="col" className="users-col--actions">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {sortRows(suppliers.data, sort, sortValues).map((supplier) => (
                <tr key={supplier.id} className={supplier.isActive ? undefined : 'user-row--inactive'}>
                  <th scope="row" data-label="Name">
                    {supplier.name} {!supplier.isActive && <span className="badge badge--bad">Inactive</span>}
                  </th>
                  <td data-label="Contact person">{supplier.contactPerson ?? '—'}</td>
                  <td data-label="Phone">{supplier.phone ?? '—'}</td>
                  <td data-label="Email">{supplier.email ?? '—'}</td>
                  <td className="users-cell--actions">
                    <button
                      type="button"
                      className="btn"
                      aria-label={`Edit ${supplier.name}`}
                      onClick={(event) => open(event.currentTarget, supplier)}
                    >
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {dialog && (
        <SupplierModal
          supplier={dialog.supplier}
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          onSaved={() => {
            setDialog(null)
            notify.success('Supplier saved.')
            void queryClient.invalidateQueries({ queryKey: ['admin'] })
          }}
        />
      )}
    </div>
  )
}
