import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { useGlide } from './useGlide'

type Place = { left: number; top?: number; width: number }

function Pills({ value, places, startFrom }: { value: string | null; places: Record<string, Place>; startFrom?: () => string | null }) {
  const group = useGlide<HTMLDivElement>(value, startFrom)
  return (
    <div ref={group} className="glide">
      {Object.entries(places).map(([name, { left, top = 0, width }]) => (
        <a
          key={name}
          href={`/${name}`}
          aria-current={name === value ? 'page' : undefined}
          ref={(item) => {
            if (item) item.getBoundingClientRect = () => new DOMRect(left, top, width, 44)
          }}
        >
          {name}
        </a>
      ))}
    </div>
  )
}

/** Pills as buttons with aria-pressed, or as labels around radios; the second stands 60px right of the first. */
function Choices({ value, radios }: { value: string; radios?: boolean }) {
  const group = useGlide<HTMLDivElement>(value)
  const place = (index: number) => (item: HTMLElement | null) => {
    if (item) item.getBoundingClientRect = () => new DOMRect(index * 60, 0, 50, 44)
  }
  return (
    <div ref={group} className="glide">
      {['one', 'two'].map((name, index) =>
        radios ? (
          <label key={name} ref={place(index)}>
            <input type="radio" name="choice" checked={name === value} readOnly />
            {name}
          </label>
        ) : (
          <button key={name} type="button" ref={place(index)} aria-pressed={name === value}>
            {name}
          </button>
        ),
      )}
    </div>
  )
}

const row = { one: { left: 0, width: 50 }, two: { left: 60, width: 100 }, below: { left: 0, top: 52, width: 80 } }
const pill = (name: string) => screen.getByText(name)

describe('useGlide', () => {
  it('leaves the first choice where it is', () => {
    render(<Pills value="one" places={row} />)
    expect(pill('one')).not.toHaveAttribute('data-glide')
  })

  it('starts the new highlight at the old choice, at its place and width, and clears the old one', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="two" places={row} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'move')
    expect(pill('two').style.getPropertyValue('--glide-x')).toBe('-60px')
    expect(pill('two').style.getPropertyValue('--glide-scale')).toBe('0.5')

    rerender(<Pills value="one" places={row} />)
    expect(pill('one')).toHaveAttribute('data-glide', 'move')
    expect(pill('one').style.getPropertyValue('--glide-x')).toBe('60px')
    expect(pill('two')).not.toHaveAttribute('data-glide')
  })

  it.each([
    ['pressed buttons', false],
    ['checked radios, on their labels', true],
  ])('follows %s', (_kind, radios) => {
    const { rerender } = render(<Choices value="one" radios={radios} />)
    rerender(<Choices value="two" radios={radios} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'move')
    expect(pill('two').style.getPropertyValue('--glide-x')).toBe('-60px')
  })

  it('fades in on another line, and when nothing was chosen before', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="below" places={row} />)
    expect(pill('below')).toHaveAttribute('data-glide', 'fade')

    rerender(<Pills value={null} places={row} />)
    rerender(<Pills value="two" places={row} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'fade')
  })

  it('does nothing when the choice stays, or only appears later (its pills were still loading)', () => {
    const { rerender } = render(<Pills value="two" places={{ one: row.one }} />)
    rerender(<Pills value="two" places={row} />)
    rerender(<Pills value="two" places={{ ...row, two: { left: 200, width: 90 } }} />)
    expect(pill('two')).not.toHaveAttribute('data-glide')
  })

  it('forgets the glide when it ends, so showing the group again does not play it again', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="two" places={row} />)
    fireEvent.animationEnd(pill('two'))
    expect(pill('two')).not.toHaveAttribute('data-glide')
  })

  it('keeps a new glide when the one before it ends late', () => {
    const { rerender } = render(<Pills value="one" places={row} />)
    rerender(<Pills value="two" places={row} />)
    rerender(<Pills value="one" places={row} />)
    fireEvent.animationEnd(pill('two'))
    expect(pill('one')).toHaveAttribute('data-glide', 'move')
  })

  it('can start from a link that was left on the page before', () => {
    render(<Pills value="two" places={row} startFrom={() => '/one'} />)
    expect(pill('two')).toHaveAttribute('data-glide', 'move')
  })
})
