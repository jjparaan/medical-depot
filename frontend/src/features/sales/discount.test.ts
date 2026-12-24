import { describe, expect, it } from 'vitest'
import { applyDiscount } from './discount'

describe('applyDiscount', () => {
  it.each([
    [112, true, 12, 20, 80],
    [112, false, 0, 22.4, 89.6],
    [29.97, true, 3.21, 5.35, 21.41], // 3 x 9.99
    [0, true, 0, 0, 0],
    [0.14, true, 0.01, 0.03, 0.1], // 0.14 / 1.12 is exactly half a centavo over 0.12
  ])('takes %s (VAT-registered: %s) as the server does', (gross, vatRegistered, vatRemoved, discount, net) => {
    expect(applyDiscount(gross, vatRegistered)).toEqual({ vatRemoved, discount, net })
  })
})
