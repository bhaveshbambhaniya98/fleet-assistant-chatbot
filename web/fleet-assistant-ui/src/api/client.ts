// Small typed API module. The JWT lives in memory and sessionStorage (see docs/DECISIONS.md).

export const API_URL: string = import.meta.env.VITE_API_URL ?? 'http://localhost:5080'
const TOKEN_KEY = 'fleet.token'
const USER_KEY = 'fleet.user'

export type Role = 'Admin' | 'Employee'
export interface User { id: number; name: string; email: string; role: Role }
export interface LoginResponse { token: string; expiresAt: string; user: User }
export interface Conversation { id: number; title: string; updatedAt: string }
export interface Message { id: number; role: 'user' | 'assistant'; content: string; sources: string[] | null; createdAt: string }

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

let token: string | null = sessionStorage.getItem(TOKEN_KEY)

export function getToken() { return token }
export function getStoredUser(): User | null {
  const raw = sessionStorage.getItem(USER_KEY)
  return raw ? (JSON.parse(raw) as User) : null
}
export function setSession(t: string, user: User) {
  token = t
  sessionStorage.setItem(TOKEN_KEY, t)
  sessionStorage.setItem(USER_KEY, JSON.stringify(user))
}
export function clearSession() {
  token = null
  sessionStorage.removeItem(TOKEN_KEY)
  sessionStorage.removeItem(USER_KEY)
}

function handleUnauthorized() {
  clearSession()
  if (window.location.pathname !== '/login') window.location.assign('/login')
}

async function errorFrom(res: Response): Promise<ApiError> {
  let message = `Request failed (${res.status})`
  try {
    const problem = await res.json()
    const firstError = problem.errors && (Object.values(problem.errors)[0] as string[] | undefined)?.[0]
    message = firstError ?? problem.detail ?? problem.title ?? message
  } catch { /* not JSON */ }
  return new ApiError(res.status, message)
}

/** fetch with the bearer token; on 401 clears the session and redirects to /login. */
export async function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers)
  if (token) headers.set('Authorization', `Bearer ${token}`)
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  const res = await fetch(`${API_URL}${path}`, { ...init, headers })
  if (res.status === 401 && path !== '/api/auth/login') {
    handleUnauthorized()
    throw new ApiError(401, 'Your session has expired. Please log in again.')
  }
  if (!res.ok) throw await errorFrom(res)
  return res
}

async function json<T>(path: string, init?: RequestInit): Promise<T> {
  return (await (await apiFetch(path, init)).json()) as T
}

export const login = (email: string, password: string) =>
  json<LoginResponse>('/api/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) })

export const getMe = () => json<User>('/api/auth/me')
export const listConversations = () => json<Conversation[]>('/api/conversations')
export const getMessages = (id: number) => json<Message[]>(`/api/conversations/${id}/messages`)
export const deleteConversation = (id: number) => apiFetch(`/api/conversations/${id}`, { method: 'DELETE' })

/**
 * Starts a streamed answer. Returns the conversation id (from X-Conversation-Id) and a reader
 * that yields decoded text chunks.
 */
export async function streamChat(conversationId: number | null, message: string, signal: AbortSignal) {
  const res = await apiFetch('/api/chat/stream', {
    method: 'POST',
    body: JSON.stringify({ conversationId, message }),
    signal,
  })
  const id = Number(res.headers.get('X-Conversation-Id'))
  const reader = res.body!.getReader()
  const decoder = new TextDecoder()
  async function* chunks() {
    while (true) {
      const { done, value } = await reader.read()
      if (done) break
      const text = decoder.decode(value, { stream: true })
      if (text) yield text
    }
  }
  return { conversationId: id, chunks: chunks() }
}
