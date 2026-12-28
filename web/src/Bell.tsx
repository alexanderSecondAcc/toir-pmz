import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from './api'
import { dateTime } from './labels'
import { useData, useLive } from './live'
import { act, toast } from './ui'
import type { Notification as Item } from './types'

const pages: Record<string, string> = { request: '/requests?id=', maintenance: '/schedule?', material: '/materials?', report: '/reports?' }

export function Bell() {
  const [open, setOpen] = useState(false)
  const { data, reload } = useData<Item[]>('notifications')
  const navigate = useNavigate()
  const unread = data?.filter(n => !n.isRead).length ?? 0

  useLive(e => {
    if (e.type === 'data.changed') return
    toast(`${e.title}. ${e.text}`, 'info')
    // системное уведомление, если вкладка не на виду
    if (document.hidden && 'Notification' in window && Notification.permission === 'granted') new Notification(e.title, { body: e.text })
  })

  function toggle() {
    if ('Notification' in window && Notification.permission === 'default') void Notification.requestPermission()
    setOpen(!open)
  }

  function go(n: Item) {
    const page = pages[n.type.split('.')[0]]
    setOpen(false)
    if (page) navigate(page.endsWith('=') ? page + n.entityId : page.slice(0, -1))
  }

  return (
    <div className="bell">
      <button onClick={toggle} aria-expanded={open}>Уведомления{unread > 0 && <b>{unread}</b>}</button>
      {open && (
        <div className="bell-list">
          {unread > 0 && <button className="link" onClick={() => act(() => api.post('notifications/read-all')).then(reload)}>Отметить все прочитанными</button>}
          {data?.length ? data.map(n => (
            <button key={n.id} className={n.isRead ? 'item' : 'item unread'} onClick={() => go(n)}>
              <b>{n.title}</b><span>{n.text}</span><small>{dateTime(n.createdAt)}</small>
            </button>
          )) : <p className="empty">Уведомлений нет</p>}
        </div>
      )}
    </div>
  )
}
