import type { CurrentUser, LoginRequest, RegisterRequest, RegisterResponse } from '../types/api'
import { apiRequest } from './api'

export function getCurrentUser(): Promise<CurrentUser> {
  return apiRequest<CurrentUser>('/api/v1/auth/me', { notifyUnauthorized: false })
}

export function login(request: LoginRequest): Promise<void> {
  return apiRequest('/api/v1/auth/login', { method: 'POST', body: request, notifyUnauthorized: false })
}

export function logout(): Promise<void> {
  return apiRequest('/api/v1/auth/logout', { method: 'POST', notifyUnauthorized: false })
}

export function register(request: RegisterRequest): Promise<RegisterResponse> {
  // Send only the documented fields; roles are always assigned by the server.
  const body: RegisterRequest = {
    email: request.email,
    password: request.password,
    invitationCode: request.invitationCode,
  }
  return apiRequest<RegisterResponse>('/api/v1/auth/register', { method: 'POST', body })
}
