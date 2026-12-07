import { ApiError } from '@/shared/api/client'
import { splitErrors } from '@/shared/lib/formErrors'
import type { SplitErrors } from '@/shared/lib/formErrors'

const refusals: Record<number, string> = {
  403: 'You are not allowed to change this account.',
  404: 'This user no longer exists.',
  409: 'That change is not allowed.',
}

/**
 * Turns a failed save into field errors plus a form-level message. A 400 is split by `splitErrors`; a 403/404/409 refusal shows the
 * server's explanation (ProblemDetails `detail`) when it sent one, so the person learns which rule they hit.
 */
export function describeFailure(error: unknown, renderedKeys: string[], fallback: string): SplitErrors {
  if (error instanceof ApiError && error.status in refusals) {
    const detail = (error as ApiError & { detail?: unknown }).detail
    return { fieldErrors: {}, formMessage: typeof detail === 'string' && detail ? detail : refusals[error.status] }
  }
  return splitErrors(error, renderedKeys, fallback)
}
