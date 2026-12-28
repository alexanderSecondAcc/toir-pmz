// Сквозная проверка сценариев из задания на запущенной системе: node tests/smoke.mjs
// Создаёт заявки в базе, поэтому запускать только на учебном стенде.
import assert from 'node:assert/strict'

const URL = process.env.TOIR_URL ?? 'http://localhost:3000'
const PASSWORD = 'Toir2027!'
let passed = 0

async function call(token, method, path, body) {
  const r = await fetch(`${URL}/api/${path}`, {
    method, headers: { 'Content-Type': 'application/json', ...(token && { Authorization: `Bearer ${token}` }) },
    body: body && JSON.stringify(body)
  })
  const type = r.headers.get('content-type') ?? ''
  return { status: r.status, body: type.includes('json') ? await r.json() : Buffer.from(await r.arrayBuffer()), headers: r.headers }
}
const login = async name => {
  const r = await call(null, 'POST', 'auth/login', { email: `${name}@pmz.local`, password: PASSWORD })
  assert.equal(r.status, 200, `вход ${name}: ${r.status}`)
  return r.body
}
async function step(name, fn) {
  try { await fn(); passed++; console.log(`  ok  ${name}`) }
  catch (e) { console.log(` FAIL ${name}\n      ${e.message}`); process.exitCode = 1 }
}
const expect = (r, status) => { assert.equal(r.status, status, `ожидался ${status}, получен ${r.status}: ${JSON.stringify(r.body).slice(0, 200)}`); return r.body }
const waitFor = async fn => { for (let i = 0; i < 40; i++) { const v = await fn(); if (v) return v; await new Promise(r => setTimeout(r, 250)) } throw new Error('не дождались') }

const names = ['ivanov', 'petrov', 'foreman1', 'worker2', 'belov', 'gromov', 'admin']
const sessions = Object.fromEntries(await Promise.all(names.map(async n => [n, await login(n)])))
const T = Object.fromEntries(names.map(n => [n, sessions[n].accessToken]))
const as = who => (method, path, body) => call(T[who], method, path, body)
const [master, master2, foreman, worker2, engineer, head, admin] = names.map(as)

const equipment = expect(await head('GET', 'equipment?size=500'), 200).items
const eq = inv => equipment.find(e => e.inventoryNumber === inv).id
const materials = expect(await head('GET', 'materials'), 200)
const mat = code => materials.find(m => m.code === code)

console.log('Сценарий 1. Аварийная заявка')
let id
const clientId = crypto.randomUUID()
const input = { clientId, equipmentId: eq('EQ-001'), type: 'emergency', priority: 'high', description: 'При работе станка 16К20 оборвался ремень привода, заклинило шпиндель', cause: 'Износ ремня', brigadeId: 1 }
await step('мастер создаёт заявку, бригада назначена', async () => {
  const r = expect(await master('POST', 'requests', input), 201)
  id = r.id
  assert.equal(r.status, 'assigned')
  assert.equal(expect(await master('GET', 'equipment/by-code/EQ-001'), 200).status, 'repair')
})
await step('повтор с тем же clientId не создаёт дубль', async () => assert.equal(expect(await master('POST', 'requests', input), 200).id, id))
await step('списать до начала работ нельзя', async () => expect(await foreman('POST', `requests/${id}/writeoffs`, { materialId: mat('М-005').id, quantity: 1, comment: 'тест' }), 409))
await step('бригада начинает работы', async () => assert.equal(expect(await foreman('POST', `requests/${id}/start`), 200).status, 'in_progress'))
await step('бригадир списывает подшипники, остаток уменьшается', async () => {
  const before = expect(await head('GET', `materials/${mat('М-005').id}`), 200).stock
  const body = { materialId: mat('М-005').id, quantity: 2, comment: 'Замена опор', clientId: crypto.randomUUID() }
  assert.equal(expect(await foreman('POST', `requests/${id}/writeoffs`, body), 200).stockLeft, before - 2)
  assert.equal(expect(await foreman('POST', `requests/${id}/writeoffs`, body), 200).stockLeft, before - 2)   // повтор не списывает второй раз
})
await step('больше остатка списать нельзя', async () => expect(await foreman('POST', `requests/${id}/writeoffs`, { materialId: mat('М-004').id, quantity: 9999, comment: 'тест' }), 409))
await step('без отчёта завершить нельзя', async () => expect(await foreman('POST', `requests/${id}/complete`, { report: '' }), 400))
await step('пауза «нет материалов» и продолжение', async () => {
  expect(await foreman('POST', `requests/${id}/wait`), 200)
  expect(await foreman('POST', `requests/${id}/start`), 200)
})
await step('бригадир завершает, мастер закрывает', async () => {
  expect(await foreman('POST', `requests/${id}/complete`, { report: 'Ремень и подшипники заменены' }), 200)
  expect(await master('POST', `requests/${id}/close`), 200)
  assert.equal(expect(await master('GET', 'equipment/by-code/EQ-001'), 200).status, 'active')
  assert.equal(expect(await master('GET', `requests/${id}`), 200).history.length, 6)
})
await step('закрытую заявку нельзя начать снова', async () => expect(await foreman('POST', `requests/${id}/start`), 409))

console.log('Сценарий 2. Плановое ТО')
await step('TO-1 10.03 закрыто, назначено TO-2 на 10.06', async () => {
  const day = 10 + Math.floor(Math.random() * 18), year = 2030 + Math.floor(Math.random() * 60)   // чтобы тест можно было повторять
  const plan = expect(await engineer('POST', 'schedule', { equipmentId: eq('EQ-001'), typeCode: 'TO-1', plannedDate: `${year}-03-${day}`, brigadeId: 1 }), 201)
  const r = expect(await engineer('POST', `schedule/${plan.id}/request`), 200)
  expect(await engineer('POST', `schedule/${plan.id}/request`), 409)
  expect(await foreman('POST', `requests/${r.id}/start`), 200)
  expect(await foreman('POST', `requests/${r.id}/complete`, { report: 'Осмотр, замена масла и фильтров' }), 200)
  assert.equal(expect(await master('POST', `requests/${r.id}/close`), 200).nextMaintenance, `${year}-06-${day}`)
  const next = expect(await engineer('GET', `schedule?from=${year}-06-01&to=${year}-06-30`), 200)
  assert.equal(next[0].typeCode, 'TO-2')
  expect(await engineer('DELETE', `schedule/${next[0].id}`), 204)
})

console.log('Сценарий 3. Отчёты')
const today = new Date().toISOString().slice(0, 10), from = new Date(Date.now() - 90 * 864e5).toISOString().slice(0, 10)
for (const [type, format, magic] of [['downtime', 'pdf', '%PDF'], ['requests', 'xlsx', 'PK'], ['materials', 'pdf', '%PDF']])
  await step(`${type} в ${format}`, async () => {
    const r = expect(await head('POST', 'reports', { type, format, from, to: today, workshopId: null }), 202)
    await waitFor(async () => ['ready', 'failed'].includes((await head('GET', 'reports')).body.find(x => x.id === r.id).status))
    const file = await head('GET', `reports/${r.id}/file`)
    expect(file, 200)
    assert.equal(file.body.subarray(0, magic.length).toString(), magic)
    assert.ok(expect(await head('GET', `reports/${r.id}/data`), 200).rows.length > 0)
    expect(await engineer('GET', `reports/${r.id}/file`), 404)   // чужой отчёт
  })

await step('дашборд считается', async () => {
  const d = expect(await head('GET', 'dashboard'), 200)
  assert.equal(d.equipmentTotal, equipment.length)
  assert.ok(d.downtimeByWorkshop.length > 0)
})

console.log('Права и безопасность')
await step('без токена 401', async () => expect(await call(null, 'GET', 'requests'), 401))
await step('мастер видит только свой цех', async () => {
  assert.ok(expect(await master2('GET', 'equipment'), 200).items.every(e => e.workshopId === 2))
  expect(await master2('GET', `requests/${id}`), 404)
})
await step('рабочий видит только заявки своей бригады', async () => assert.ok(expect(await worker2('GET', 'requests'), 200).items.every(r => r.brigadeId === 2)))
await step('инженер видит всё, но не списывает материалы', async () => {
  expect(await engineer('GET', `requests/${id}`), 200)
  expect(await engineer('POST', `requests/${id}/writeoffs`, { materialId: 1, quantity: 1, comment: 'тест' }), 403)
})
await step('пользователями управляет только администратор', async () => { expect(await head('GET', 'users'), 403); expect(await admin('GET', 'users'), 200) })
await step('SQL-инъекция в поиске безвредна', async () => assert.equal(expect(await head('GET', `equipment?search=${encodeURIComponent("' OR 1=1; DROP TABLE core.equipment;--")}`), 200).total, 0))
await step('неверные данные: 400 с описанием полей', async () => assert.ok(expect(await master('POST', 'requests', { ...input, priority: 'x' }), 400).errors))
await step('refresh-токен одноразовый', async () => {
  const token = sessions.petrov.refreshToken
  expect(await call(null, 'POST', 'auth/refresh', { refreshToken: token }), 200)
  expect(await call(null, 'POST', 'auth/refresh', { refreshToken: token }), 401)
})
await step('уведомления: мастер цеха 1 получил, цех 2 нет', async () => {
  await waitFor(async () => (await master('GET', 'notifications')).body.some(n => n.entityId === id && n.type === 'request.created'))
  assert.ok(!(await master2('GET', 'notifications')).body.some(n => n.entityId === id && n.type.startsWith('request')))
})
await step('операции попали в журнал', async () => await waitFor(async () => (await admin('GET', `audit?search=requests/${id}/close`)).body.total > 0))
await step('лимит 100 запросов в минуту', async () => {
  const codes = await Promise.all(Array.from({ length: 110 }, () => worker2('GET', 'workshops').then(r => r.status)))
  assert.ok(codes.includes(429))
})
console.log(`\nПройдено: ${passed}`)
