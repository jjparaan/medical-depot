import { act, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Loading } from './Loading'
import { useReveal } from '@/shared/lib/useSlow'

function Page({ pending }: { pending: boolean }) {
  const reveal = useReveal(pending)
  return pending ? <Loading label="Loading products…" shape="cards" items={3} /> : <p className={reveal}>Alcohol</p>
}
const wait = (ms: number) => act(() => vi.advanceTimersByTime(ms))
const shapes = (container: HTMLElement) => container.querySelectorAll('.skeleton__item')

describe('Loading', () => {
  beforeEach(() => void vi.useFakeTimers())
  afterEach(() => void vi.useRealTimers())

  it('says it is loading at once and shows the shapes only after 200 ms, hidden from screen readers', () => {
    const { container } = render(<Page pending />)
    expect(screen.getByRole('status')).toHaveTextContent('Loading products…')
    wait(199)
    expect(shapes(container)).toHaveLength(0)
    wait(1)
    expect(shapes(container)).toHaveLength(3)
    expect(container.querySelector('.skeleton')).toHaveAttribute('aria-hidden', 'true')
  })

  it('fades the content in only when the shapes were seen', () => {
    const slow = render(<Page pending />)
    wait(200)
    slow.rerender(<Page pending={false} />)
    expect(screen.getByText('Alcohol')).toHaveClass('reveal')
    slow.unmount()

    const quick = render(<Page pending />)
    wait(150)
    quick.rerender(<Page pending={false} />)
    wait(500)
    expect(screen.getByText('Alcohol')).not.toHaveClass('reveal')
  })

  it('takes the class away 500 ms after a slow load, so content mounted again does not fade', () => {
    const page = render(<Page pending />)
    wait(200)
    page.rerender(<Page pending={false} />)
    wait(499)
    expect(screen.getByText('Alcohol')).toHaveClass('reveal')
    wait(1)
    expect(screen.getByText('Alcohol')).not.toHaveClass('reveal')
  })

  it('gives no class to content that is mounted again later', () => {
    function List({ pending, empty }: { pending: boolean; empty: boolean }) {
      const reveal = useReveal(pending)
      return pending || empty ? null : <p className={reveal}>Alcohol</p>
    }
    const list = render(<List pending empty={false} />)
    wait(200)
    list.rerender(<List pending={false} empty={false} />)
    wait(500)
    list.rerender(<List pending={false} empty />)
    list.rerender(<List pending={false} empty={false} />)
    expect(screen.getByText('Alcohol')).not.toHaveClass('reveal')
  })
})
