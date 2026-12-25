import { useEffect, useState } from 'react'

/** Loading that is over sooner than this shows no shapes: they would only flash. */
const SHAPES_AFTER_MS = 200
/** Long after the fade is over, so that taking its class away changes nothing on screen. */
const FORGET_AFTER_MS = 500

/**
 * Whether something has been going on long enough to show that it is: true once `active` has lasted 200 ms, and false again
 * 500 ms after it ended, so that what is drawn later is not taken for what has just arrived.
 */
export function useSlow(active: boolean): boolean {
  const [slow, setSlow] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setSlow(active), active ? SHAPES_AFTER_MS : FORGET_AFTER_MS)
    return () => clearTimeout(timer)
  }, [active])
  return slow
}

/** The class for content that takes the place of loading shapes: it fades in, but only when the shapes were on screen. */
export function useReveal(pending: boolean): string | undefined {
  const slow = useSlow(pending)
  return slow && !pending ? 'reveal' : undefined
}
