import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useQuery } from '@tanstack/react-query'
import { describe, expect, it, vi } from 'vitest'
import { api } from '@/shared/api/client'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { ReportSection } from './ReportSection'

const ITEMS = 'GET /api/admin/reports/items'

function Harness({ onExport }: { onExport: (items: string[]) => void }) {
  const query = useQuery({ queryKey: ['items'], queryFn: () => api<string[]>('/admin/reports/items') })
  return (
    <ReportSection
      id="items"
      title="Items"
      intro="What the items mean."
      query={query}
      isEmpty={(items) => items.length === 0}
      emptyText="Nothing here."
      onExport={onExport}
    >
      {(items) => (
        <ul>
          {items.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>
      )}
    </ReportSection>
  )
}

describe('ReportSection', () => {
  it('shows a loading status, then the content with an Export CSV button that passes the data on', async () => {
    const onExport = vi.fn()
    mockApi({ ...signedIn('Owner'), [ITEMS]: () => ['one', 'two'] })
    const user = userEvent.setup()

    renderRoute(<Harness onExport={onExport} />)

    expect(screen.getByRole('status')).toHaveTextContent('Loading')
    expect(await screen.findByRole('heading', { name: 'Items' })).toBeInTheDocument()
    expect(screen.getByText('What the items mean.')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Items' })).toBeInTheDocument()
    expect((await screen.findAllByRole('listitem')).map((li) => li.textContent)).toEqual(['one', 'two'])
    await user.click(screen.getByRole('button', { name: 'Export CSV' }))
    expect(onExport).toHaveBeenCalledWith(['one', 'two'])
  })

  it('shows the empty message and no export button when there is nothing to show', async () => {
    mockApi({ ...signedIn('Owner'), [ITEMS]: () => [] })

    renderRoute(<Harness onExport={vi.fn()} />)

    expect(await screen.findByText('Nothing here.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument()
  })

  it('shows an error with a Retry button that loads the report again', async () => {
    let calls = 0
    mockApi({
      ...signedIn('Owner'),
      [ITEMS]: () => (++calls === 1 ? jsonResponse(500, { title: 'boom' }) : ['recovered']),
    })
    const user = userEvent.setup()

    renderRoute(<Harness onExport={vi.fn()} />)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this report.')
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('recovered')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})
