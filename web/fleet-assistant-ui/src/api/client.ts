// Small typed API module. The JWT lives in memory and sessionStorage (see docs/DECISIONS.md).

export const API_URL: string = import.meta.env.VITE_API_URL ?? 'http://localhost:5080'
const TOKEN_KEY = 'fleet.token'
const USER_KEY = 'fleet.user'

export type Role = 'Admin' | 'Employee'
export interface User { id: number; name: string; email: string; role: Role }
export interface LoginResponse { token: string; expiresAt: string; user: User }
export interface Conversation { id: number; title: string; updatedAt: string }
export type ReportStatus = 'PendingApproval' | 'Approved' | 'Rejected'
export interface Report { id: number; month: string; content: string; status: ReportStatus; createdAt: string; reviewedAt: string | null }
export interface DocumentInfo { id: number; fileName: string; uploadedAt: string; chunkCount: number }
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
  // FormData sets its own multipart Content-Type with the boundary.
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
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

export const listDocuments = () => json<DocumentInfo[]>('/api/documents')
export const deleteDocument = (id: number) => apiFetch(`/api/documents/${id}`, { method: 'DELETE' })
export const listReports = () => json<Report[]>('/api/reports')
export const generateReport = (month: string) =>
  json<Report>('/api/reports/monthly', { method: 'POST', body: JSON.stringify({ month }) })
export const approveReport = (id: number) => json<{ id: number; status: ReportStatus }>(`/api/reports/${id}/approve`, { method: 'POST' })
export const rejectReport = (id: number) => json<{ id: number; status: ReportStatus }>(`/api/reports/${id}/reject`, { method: 'POST' })

/** The original file as a Blob (the API needs the bearer token, so a plain link can't be used). */
export async function getDocumentFile(id: number): Promise<Blob> {
  return (await apiFetch(`/api/documents/${id}/file`)).blob()
}
export function uploadDocument(file: File) {
  const form = new FormData()
  form.append('file', file)
  return json<{ id: number; fileName: string; chunkCount: number }>('/api/documents', { method: 'POST', body: form })
}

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
