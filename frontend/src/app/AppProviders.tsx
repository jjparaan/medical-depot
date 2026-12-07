import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { useState } from 'react'
import type { ReactNode } from 'react'
import { AuthProvider } from '../auth/AuthContext'
import { InquiryCartProvider } from '../inquiry/InquiryCartContext'

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: import.meta.env.MODE === 'test' ? false : 1,
        refetchOnWindowFocus: false,
        staleTime: 15_000,
      },
    },
  })
}

export function AppProviders({ children }: { children: ReactNode }) {
  const [queryClient] = useState(createQueryClient)
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <InquiryCartProvider>{children}</InquiryCartProvider>
      </AuthProvider>
    </QueryClientProvider>
  )
}
