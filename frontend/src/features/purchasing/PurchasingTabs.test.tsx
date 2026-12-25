import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { PurchasingTabs } from './PurchasingTabs'

// Two different page components, as in the app: the tabs are drawn anew on the other page.
function OrdersScreen() {
  return <PurchasingTabs />
}

function SuppliersScreen() {
  return <PurchasingTabs />
}

function open(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/admin/purchasing" element={<OrdersScreen />} />
        <Route path="/admin/purchasing/suppliers" element={<SuppliersScreen />} />
      </Routes>
    </MemoryRouter>,
  )
}

const tab = (name: string) => screen.getByRole('link', { name })

describe('PurchasingTabs', () => {
  // jsdom has no sizes, and without them every highlight only fades: the two tabs stand side by side here.
  beforeEach(() => {
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      return new DOMRect(this.textContent === 'Suppliers' ? 80 : 0, 0, 60, 44)
    })
  })
  afterEach(() => vi.restoreAllMocks())

  it('moves the underline only after a click on the other tab, not when a page is opened', async () => {
    const user = userEvent.setup()
    const first = open('/admin/purchasing')
    expect(tab('Orders')).not.toHaveAttribute('data-glide')

    await user.click(tab('Suppliers'))
    expect(tab('Suppliers')).toHaveAttribute('aria-current', 'page')
    expect(tab('Suppliers')).toHaveAttribute('data-glide', 'move')
    expect(tab('Suppliers').style.getPropertyValue('--glide-x')).toBe('-80px')

    await user.click(tab('Orders'))
    expect(tab('Orders')).toHaveAttribute('data-glide', 'move')
    expect(tab('Orders').style.getPropertyValue('--glide-x')).toBe('80px')

    first.unmount()
    open('/admin/purchasing/suppliers')
    expect(tab('Suppliers')).not.toHaveAttribute('data-glide')
  })
})
