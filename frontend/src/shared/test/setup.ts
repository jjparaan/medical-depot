import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { toast } from 'sonner'
import { afterEach, vi } from 'vitest'

afterEach(() => {
  toast.dismiss() // the toast store outlives a render
  cleanup()
  vi.restoreAllMocks()
  localStorage.clear()
})
