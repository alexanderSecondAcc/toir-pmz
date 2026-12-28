import { useState, type FormEvent } from 'react'
import { api } from '../api'
import { useAuth } from '../auth'

export function LoginPage() {
  const { login } = useAuth()
  const [register, setRegister] = useState(false)
  const [form, setForm] = useState({ email: '', password: '', fullName: '' })
  const [message, setMessage] = useState<{ text: string; ok: boolean }>()
  const [busy, setBusy] = useState(false)
  const field = (name: keyof typeof form) => ({ value: form[name], required: true, onChange: (e: { target: { value: string } }) => setForm({ ...form, [name]: e.target.value }) })

  async function send(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setMessage(undefined)
    try {
      if (register) {
        await api.post('auth/register', form)
        setRegister(false)
        setMessage({ text: 'Заявка на регистрацию отправлена. Войти можно после активации администратором.', ok: true })
      } else await login(form.email, form.password)
    } catch (err) { setMessage({ text: (err as Error).message, ok: false }) }
    setBusy(false)
  }

  return (
    <div className="login">
      <form onSubmit={send}>
        <img src="/icon.svg" alt="" width="40" />
        <h1>Техническое обслуживание и ремонт</h1>
        <p className="muted">АО «Приволжский машиностроительный завод»</p>
        {register && <label><span>Фамилия и инициалы</span><input {...field('fullName')} minLength={3} autoComplete="name" /></label>}
        <label><span>Email</span><input {...field('email')} type="email" autoComplete="username" autoFocus /></label>
        <label><span>Пароль</span><input {...field('password')} type="password" autoComplete={register ? 'new-password' : 'current-password'} />
          {register && <small>Не менее 8 символов, строчная и прописная буквы, цифра</small>}</label>
        {message && <p className={message.ok ? 'ok' : 'error'} role="alert">{message.text}</p>}
        <button className="primary" disabled={busy}>{register ? 'Зарегистрироваться' : 'Войти'}</button>
        <button type="button" className="link" onClick={() => { setRegister(!register); setMessage(undefined) }}>{register ? 'Уже есть учётная запись' : 'Регистрация'}</button>
      </form>
    </div>
  )
}
