import { useEffect, useState } from 'react'

/** Loading that is over sooner than this shows no shapes: they would only flash. */
const SHAPES_AFTER_MS = 200

/** Whether something has been going on long enough to show that it is. Stays true once it has. */
export function useSlow(active: boolean): boolean {
  const [slow, setSlow] = useState(false)
  useEffect(() => {
    if (!active) return
    const timer = setTimeout(() => setSlow(true), SHAPES_AFTER_MS)
    return () => clearTimeout(timer)
  }, [active])
  return slow
}

/** The class for content that takes the place of loading shapes: it fades in, but only when the shapes were on screen. */
export function useReveal(pending: boolean): string | undefined {
  const slow = useSlow(pending)
  return slow && !pending ? 'reveal' : undefined
}
