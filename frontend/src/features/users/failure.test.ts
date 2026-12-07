import { describe, expect, it } from 'vitest'
import { describeFailure } from './failure'
import { ApiError } from '@/shared/api/client'

const withDetail = (status: number, detail: string) => Object.assign(new ApiError(status, 'Conflict'), { detail })

describe('describeFailure', () => {
  it('shows the server detail of a 409, 403 or 404 when there is one', () => {
    for (const status of [403, 404, 409]) {
      expect(describeFailure(withDetail(status, 'The last active Owner cannot be deactivated.'), ['fullName'], 'x').formMessage).toBe(
        'The last active Owner cannot be deactivated.',
      )
    }
  })

  it('falls back to a plain sentence when the refusal carries no detail', () => {
    expect(describeFailure(new ApiError(409, 'Conflict'), ['fullName'], 'x').formMessage).toBe('That change is not allowed.')
  })

  it('keeps field errors for a 400 and reports anything else with the fallback', () => {
    const fields = describeFailure(new ApiError(400, 'Invalid', { fullName: ['Required.'] }), ['fullName'], 'x')
    expect(fields.fieldErrors).toEqual({ fullName: ['Required.'] })
    expect(fields.formMessage).toBeNull()
    expect(describeFailure(new TypeError('Failed to fetch'), ['fullName'], 'Could not save.').formMessage).toBe('Could not save.')
  })
})
