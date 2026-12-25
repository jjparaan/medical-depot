import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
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
