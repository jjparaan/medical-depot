import { act, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { renderApp } from '@/shared/test/render'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'

const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms))

describe('refreshing an admin page', () => {
  beforeEach(() => void vi.useFakeTimers())
  afterEach(() => void vi.useRealTimers())

  it('keeps the top bar while the sign-in is checked, and shows grey lines only after 200 ms', async () => {
    const never = new Promise(() => {})
    const routes = Object.fromEntries(Object.keys(signedIn('Owner')).map((route) => [route, () => never]))
    mockApi(routes)
    const { container } = renderApp('/admin/users')

    expect(screen.getByText('Medical Depot Admin')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Loading…')
    expect(screen.getByRole('status')).toHaveClass('sr-only')

    await wait(199)
    expect(container.querySelector('.skeleton')).toBeNull()
    await wait(1)
    expect(container.querySelector('.skeleton')).not.toBeNull()
  })
})
