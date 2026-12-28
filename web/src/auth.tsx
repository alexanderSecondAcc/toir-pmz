import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import * as api from './api'
import type { Role, User } from './types'

interface Auth {
  user: User | null
  ready: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
}
const Context = createContext<Auth>(null!)
export const useAuth = () => useContext(Context)

/** Права повторяют серверные: они лишь прячут недоступные кнопки, решает всё равно API. */
export function useCan() {
  const role = useAuth().user!.role
  const is = (...roles: Role[]) => roles.includes(role)
  return {
    role,
    create: !is('admin'),
    createPlanned: is('chief_engineer', 'rms_head', 'engineer', 'master'),
    assign: is('chief_engineer', 'rms_head', 'engineer', 'master'),
    start: is('foreman', 'worker'),
    wait: is('foreman', 'master'),
    complete: is('foreman'),
    close: is('chief_engineer', 'rms_head', 'master'),
    writeOff: is('master', 'foreman'),
    editEquipment: is('chief_engineer', 'rms_head', 'engineer', 'master'),
    manage: is('chief_engineer', 'rms_head'),
    plan: is('chief_engineer', 'rms_head', 'engineer'),
    references: is('chief_engineer', 'rms_head', 'admin'),
    reports: is('chief_engineer', 'rms_head', 'engineer', 'master'),
    users: is('admin')
  }
}

const tabs = new BroadcastChannel('toir-auth')

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [ready, setReady] = useState(false)

  useEffect(() => {
    api.setExpiredHandler(() => setUser(null))
    api.refresh().then(setUser, () => {}).finally(() => setReady(true))
    // вход и выход в одной вкладке действуют во всех
    tabs.onmessage = () => location.reload()
  }, [])

  return (
    <Context.Provider value={{
      user, ready,
      login: async (email, password) => { setUser(await api.login(email, password)); tabs.postMessage('login') },
      logout: async () => { await api.logout(); setUser(null); tabs.postMessage('logout') }
    }}>
      {children}
    </Context.Provider>
  )
}
