import { useCallback, useEffect, useRef, useState } from 'react'
import { api, request } from './api'
import type { LiveEvent } from './types'

const target = new EventTarget()

/** Поток SSE через fetch: EventSource не умеет передавать заголовок Authorization. */
export function startLive() {
  const stop = new AbortController()
  void (async () => {
    let delay = 1000
    while (!stop.signal.aborted) {
      try {
        const r = await request('GET', 'notifications/stream', undefined, stop.signal)
        // после обрыва могли пропустить события, поэтому обновляем открытые списки
        if (delay > 1000) target.dispatchEvent(new CustomEvent('event', { detail: { type: 'data.changed' } }))
        delay = 1000
        const reader = r.body!.pipeThrough(new TextDecoderStream()).getReader()
        let buffer = ''
        for (;;) {
          const { done, value } = await reader.read()
          if (done) break
          buffer += value
          const parts = buffer.split('\n\n')
          buffer = parts.pop()!
          for (const p of parts)
            if (p.startsWith('data: ')) target.dispatchEvent(new CustomEvent('event', { detail: JSON.parse(p.slice(6)) }))
        }
      } catch { /* переподключимся */ }
      await new Promise(ok => setTimeout(ok, delay))
      delay = Math.min(delay * 2, 30000)
    }
  })()
  return () => stop.abort()
}

export function useLive(handler: (e: LiveEvent) => void) {
  const ref = useRef(handler)
  ref.current = handler
  useEffect(() => {
    const fn = (e: Event) => ref.current((e as CustomEvent<LiveEvent>).detail)
    target.addEventListener('event', fn)
    return () => target.removeEventListener('event', fn)
  }, [])
}

/** Загрузка данных: перечитывает при смене пути и при событиях с сервера. path=null: не загружать. */
export function useData<T>(path: string | null) {
  const [data, setData] = useState<T>()
  const [error, setError] = useState('')
  const current = useRef(path)
  current.current = path

  const reload = useCallback(async () => {
    if (path === null) return
    try {
      const result = await api.get<T>(path)
      if (current.current === path) { setData(result); setError('') }
    } catch (e) {
      if (current.current === path) setError((e as Error).message)
    }
  }, [path])

  useEffect(() => { void reload() }, [reload])
  const timer = useRef<number>(undefined)
  useLive(() => {
    clearTimeout(timer.current)
    timer.current = window.setTimeout(() => void reload(), 400)
  })
  useEffect(() => () => clearTimeout(timer.current), [])
  return { data, error, reload }
}
