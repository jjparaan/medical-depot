import { useQueryClient } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { api, setUnauthorizedHandler, tokenStore } from '../api/client'
import type { LoginResponse, Me, Role } from '../api/types'

interface AuthApi {
  user: Me | null
  loading: boolean
  login: (username: string, password: string) => Promise<Me>
  logout: () => void
  hasRole: (...roles: Role[]) => boolean
}

const AuthContext = createContext<AuthApi | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [user, setUser] = useState<Me | null>(null)
  const [loading, setLoading] = useState(() => tokenStore.get() !== null)

  useEffect(() => {
    let cancelled = false
    setUnauthorizedHandler(() => {
      setUser(null)
      queryClient.clear()
    })
    if (tokenStore.get()) {
      api<Me>('/auth/me')
        .then((me) => {
          if (!cancelled) setUser(me)
        })
        .catch(() => {
          // A 401 has already cleared the token; any other failure simply leaves the visitor signed out.
        })
        .finally(() => {
          if (!cancelled) setLoading(false)
        })
    }
    return () => {
      cancelled = true
      setUnauthorizedHandler(null)
    }
  }, [queryClient])

  const login = useCallback(async (username: string, password: string) => {
    const response = await api<LoginResponse>('/auth/login', { method: 'POST', body: { username, password } })
    tokenStore.set(response.accessToken)
    const me: Me = { id: response.id, username: response.username, fullName: response.fullName, roles: response.roles }
    setUser(me)
    setLoading(false)
    return me
  }, [])

  const logout = useCallback(() => {
    tokenStore.clear()
    setUser(null)
    queryClient.clear()
  }, [queryClient])

  const hasRole = useCallback(
    (...roles: Role[]) => user !== null && roles.some((role) => user.roles.includes(role)),
    [user],
  )

  const value = useMemo(() => ({ user, loading, login, logout, hasRole }), [user, loading, login, logout, hasRole])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthApi {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth must be used inside <AuthProvider>')
  return context
}
