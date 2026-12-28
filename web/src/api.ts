import type { User } from './types'

// Access-токен живёт только в памяти, refresh-токен в HttpOnly cookie: скрипту он недоступен
let token: string | null = null
let onExpired: () => void = () => {}
export const setExpiredHandler = (fn: () => void) => { onExpired = fn }

export class ApiError extends Error {
  constructor(message: string, public status: number) { super(message) }
}

const headers = (json: boolean): HeadersInit => ({
  'X-Client': 'web',
  ...(json && { 'Content-Type': 'application/json' }),
  ...(token && { Authorization: `Bearer ${token}` })
})

async function toError(r: Response) {
  if (r.status === 429) return new ApiError('Слишком много запросов, подождите минуту', 429)
  const body = await r.json().catch(() => null)
  const details = body?.errors ? Object.values(body.errors as Record<string, string[]>).flat().join('. ') : null
  const fallback = r.status === 403 ? 'Недостаточно прав' : r.status === 404 ? 'Не найдено' : 'Сервер недоступен'
  const title: string | undefined = body?.title
  // стандартные заголовки ASP.NET на английском, свои сообщения на русском
  return new ApiError(details ?? (title && /[а-яё]/i.test(title) ? title : fallback), r.status)
}

async function authCall(path: string, body: unknown): Promise<User> {
  const r = await fetch(`/api/auth/${path}`, { method: 'POST', headers: headers(true), body: JSON.stringify(body) })
  if (!r.ok) throw await toError(r)
  const data = await r.json()
  token = data.accessToken
  return data.user
}

export const login = (email: string, password: string) => authCall('login', { email, password })

/** Обновление под общей блокировкой: вкладки не тратят один refresh-токен одновременно. */
export const refresh = async (): Promise<User> => {
  const run = () => authCall('refresh', {})
  return navigator.locks ? await navigator.locks.request('toir-refresh', run) : run()
}

export async function logout() {
  await fetch('/api/auth/logout', { method: 'POST', headers: headers(true), body: '{}' }).catch(() => {})
  token = null
}

let refreshing: Promise<unknown> | null = null

export async function request(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<Response> {
  const isForm = body instanceof FormData
  const send = () => fetch(`/api/${path}`, {
    method, signal, headers: headers(body !== undefined && !isForm),
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body)
  })
  let r = await send()
  if (r.status === 401) {
    try { await (refreshing ??= refresh().finally(() => { refreshing = null })) }
    catch (e) {
      if (e instanceof ApiError && e.status === 401) onExpired()
      throw e
    }
    r = await send()
  }
  if (!r.ok) throw await toError(r)
  return r
}

async function json<T>(method: string, path: string, body?: unknown): Promise<T> {
  const text = await (await request(method, path, body)).text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(path: string) => json<T>('GET', path),
  post: <T>(path: string, body?: unknown) => json<T>('POST', path, body),
  put: <T>(path: string, body: unknown) => json<T>('PUT', path, body),
  delete: (path: string) => json<void>('DELETE', path)
}

export async function download(path: string) {
  const r = await request('GET', path)
  const name = /filename="?([^";]+)/.exec(r.headers.get('Content-Disposition') ?? '')?.[1] ?? 'report'
  const url = URL.createObjectURL(await r.blob())
  Object.assign(document.createElement('a'), { href: url, download: name }).click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

/** Строка запроса без пустых параметров. */
export const query = (params: Record<string, string | number | boolean | null | undefined>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)])).toString()
