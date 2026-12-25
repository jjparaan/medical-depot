import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { Modal } from './Modal'

const radio = (label: string, name: string, checked = false) => (
  <label>
    <input type="radio" name={name} defaultChecked={checked} />
    {label}
  </label>
)

function open(children: React.ReactNode) {
  render(
    <Modal labelledBy="title" onClose={() => {}}>
      <h2 id="title">Choose</h2>
      {children}
      <button type="button">Close</button>
    </Modal>,
  )
  return userEvent.setup()
}

const named = (name: string) => screen.getByRole('radio', { name })
const close = () => screen.getByRole('button', { name: 'Close' })

describe('Modal, radio groups', () => {
  // A name that would break a selector built from it.
  const name = 'how "paid" [1]'

  it('starts on the checked radio of the first group and keeps Tab inside from it', async () => {
    const user = open(
      <>
        {radio('One', name)}
        {radio('Two', name, true)}
        {radio('Three', name)}
      </>,
    )

    expect(named('Two')).toHaveFocus()
    await user.tab({ shift: true })
    expect(close()).toHaveFocus()
    await user.tab()
    expect(named('Two')).toHaveFocus()
  })

  it('takes only the first radio of a group with none checked, each group for itself', async () => {
    const user = open(
      <>
        {radio('One', 'a')}
        {radio('Two', 'a')}
        {radio('Three', 'b')}
        {radio('Four', 'b', true)}
      </>,
    )

    expect(named('One')).toHaveFocus()
    await user.tab({ shift: true })
    expect(close()).toHaveFocus()
    await user.tab()
    expect(named('One')).toHaveFocus()
    await user.tab()
    expect(named('Four')).toHaveFocus()
  })

  // Browsers enter an unchecked group backwards at its last radio, not at the one listed as its stop.
  it('wraps Shift+Tab from any radio of an unchecked group that comes first', async () => {
    const user = open(
      <>
        {radio('One', name)}
        {radio('Two', name)}
      </>,
    )

    named('Two').focus()
    await user.tab({ shift: true })
    expect(close()).toHaveFocus()
  })

  it.each(['One', 'Two', 'Three'])('wraps Tab from radio %s of an unchecked group that comes last', async (label) => {
    render(
      <Modal labelledBy="title" onClose={() => {}}>
        <h2 id="title">Choose</h2>
        <button type="button">Close</button>
        {radio('One', name)}
        {radio('Two', name)}
        {radio('Three', name)}
      </Modal>,
    )
    const user = userEvent.setup()

    named(label).focus()
    await user.tab()
    expect(close()).toHaveFocus()
  })
})

describe('Modal, opening from its button', () => {
  // jsdom lays nothing out: the dialog is at 0,0 and the button where the test says it is.
  const placed = (button: HTMLElement, left: number, top: number, width = 40, height = 20) => {
    button.getBoundingClientRect = () =>
      ({ left, top, width, height, right: left + width, bottom: top + height }) as DOMRect
  }

  const button = (text: string) => {
    const element = document.body.appendChild(document.createElement('button'))
    element.textContent = text
    return element
  }

  afterEach(() => {
    document.body.querySelectorAll(':scope > button').forEach((element) => element.remove())
  })

  const modal = (returnFocusTo?: React.RefObject<HTMLElement | null>, text = 'Choose') => (
    <Modal labelledBy="title" onClose={() => {}} returnFocusTo={returnFocusTo}>
      <h2 id="title">{text}</h2>
      <button type="button">Close</button>
    </Modal>
  )

  const shiftOf = (dialog: HTMLElement) => [
    dialog.getAttribute('data-opens-from'),
    dialog.style.getPropertyValue('--open-x'),
    dialog.style.getPropertyValue('--open-y'),
  ]

  it('starts towards the element that had focus', () => {
    const opener = button('Open')
    placed(opener, -10, 390)
    opener.focus()
    render(modal())

    expect(shiftOf(screen.getByRole('dialog'))).toEqual(['button', '1px', '24px'])
  })

  it('takes the element focus returns to before the one that had focus', () => {
    const other = button('Other')
    placed(other, -10, 390)
    other.focus()
    const opener = button('Open')
    placed(opener, 380, -5, 40, 10)
    render(modal({ current: opener }))

    expect(shiftOf(screen.getByRole('dialog'))).toEqual(['button', '24px', '0px'])
  })

  it('has no place to start from when the button has no size', () => {
    button('Open').focus()
    render(modal())

    expect(shiftOf(screen.getByRole('dialog'))).toEqual([null, '', ''])
  })

  it('takes the page itself for no button', () => {
    placed(document.body, 0, 0, 1024, 768)
    try {
      render(modal())
      expect(shiftOf(screen.getByRole('dialog'))).toEqual([null, '', ''])
    } finally {
      Reflect.deleteProperty(document.body, 'getBoundingClientRect')
    }
  })

  it('keeps its starting place when what is in the open window changes', () => {
    const opener = button('Open')
    placed(opener, -10, 390)
    const ref = { current: opener }
    const { rerender } = render(modal(ref))
    const before = shiftOf(screen.getByRole('dialog'))

    placed(opener, 380, -5, 40, 10)
    rerender(modal(ref, 'Saved'))

    expect(screen.getByRole('heading', { name: 'Saved' })).toBeInTheDocument()
    expect(shiftOf(screen.getByRole('dialog'))).toEqual(before)
  })
})
