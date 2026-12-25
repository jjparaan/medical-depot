import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { ToggleField } from './Field'

function Example({ onChange, ...rest }: { onChange?: (checked: boolean) => void; disabled?: boolean; hint?: string; error?: string }) {
  const [on, setOn] = useState(false)
  return (
    <ToggleField
      id="low"
      label="Low stock only"
      checked={on}
      onChange={(checked) => {
        setOn(checked)
        onChange?.(checked)
      }}
      {...rest}
    />
  )
}

describe('ToggleField', () => {
  it('is a switch with its label as the name, turned by a click on either and by Space', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<Example onChange={onChange} />)
    const toggle = screen.getByRole('switch', { name: 'Low stock only' })
    expect(toggle).not.toBeChecked()

    await user.click(toggle)
    expect(toggle).toBeChecked()
    await user.click(screen.getByText('Low stock only'))
    expect(toggle).not.toBeChecked()
    toggle.focus()
    await user.keyboard(' ')
    expect(toggle).toBeChecked()
    expect(onChange.mock.calls).toEqual([[true], [false], [true]])
  })

  it('does nothing while disabled', async () => {
    const onChange = vi.fn()
    render(<Example onChange={onChange} disabled />)
    await userEvent.click(screen.getByText('Low stock only'))
    expect(screen.getByRole('switch')).toBeDisabled()
    expect(onChange).not.toHaveBeenCalled()
  })

  it('is described by its hint and then its error, and has no description without them', () => {
    const { rerender } = render(<Example hint="Shown in the shop." error="Not allowed." />)
    expect(screen.getByRole('switch')).toHaveAccessibleDescription('Shown in the shop. Not allowed.')
    expect(screen.getByRole('switch')).toHaveAttribute('aria-invalid', 'true')
    rerender(<Example />)
    expect(screen.getByRole('switch')).not.toHaveAttribute('aria-describedby')
    expect(screen.getByRole('switch')).not.toHaveAttribute('aria-invalid')
  })
})
