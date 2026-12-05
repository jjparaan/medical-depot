import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { '/api': 'http://localhost:5080' },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    css: false,
    // The default 5s is too tight for the heaviest userEvent form tests when all files run in parallel on a busy
    // machine or CI runner (the slowest regularly took 3-5s, and one run hit the limit).
    testTimeout: 20_000,
    hookTimeout: 20_000,
  },
})
