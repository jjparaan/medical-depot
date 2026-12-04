import type { Me, Role } from '../api/types'

/** Pretends a user with the given role is signed in: stores a token and returns the /auth/me route for mockApi. */
export function signedIn(role: Role, fullName = `Test ${role}`) {
  localStorage.setItem('md.token', 'test-token')
  return {
    'GET /api/auth/me': (): Me => ({
      id: 'u1',
      email: `${role.toLowerCase()}@test.local`,
      fullName,
      roles: [role],
    }),
  }
}
