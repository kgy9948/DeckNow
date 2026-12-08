// DeckNow PC 호스트 API (태블릿 · Wear OS 앱과 같음). 통신은 transport.js 가 맡는다.
import storage from '@system.storage'
import transport from './transport.js'
import { t } from './i18n.js'

let pc = null   // { id, name, address, port, token }

export function loadPc() {
  return new Promise((resolve) => {
    storage.get({
      key: 'pc', default: '',
      success: (v) => { try { pc = v ? JSON.parse(v) : null } catch (e) { pc = null } resolve(pc) },
      fail: () => resolve(null)
    })
  })
}

export function savePc(p) {
  pc = p
  return new Promise((resolve) => storage.set({ key: 'pc', value: p ? JSON.stringify(p) : '', complete: () => resolve() }))
}

export function currentPc() { return pc }
export const via = transport.via   // 'direct' | 'phone'

function err(code, text) {
  let msg = text
  try { const o = JSON.parse(text); if (o && o.error) msg = o.error } catch (e) {}
  const e = new Error(msg || ('HTTP ' + code)); e.code = code; return e
}

/** method, path → 응답 본문(문자열). 실패하면 Error(code) */
export async function call(method, path, body) {
  const r = await transport.request(pc, method, path, body)
  if (r.code === 0) throw err(0, r.body || t('연결 안 됨', 'Not connected'))
  if (r.code < 200 || r.code > 299) throw err(r.code, r.body)
  return r.body
}
export async function getJson(path) { return JSON.parse(await call('GET', path)) }
export async function post(path, body) { const s = await call('POST', path, body || ''); return s ? JSON.parse(s) : {} }

/** 주소 확인 → PIN 페어링 (PC 직접 방식만) */
export async function hello(address, port) {
  const r = await transport.raw('GET', 'http://' + address + ':' + port + '/api/hello')
  if (r.code !== 200) throw err(r.code, r.body)
  const o = JSON.parse(r.body)
  return { id: o.id, name: o.name, address, port }
}
export async function pair(p, pin, deviceName) {
  const r = await transport.raw('POST', 'http://' + p.address + ':' + p.port + '/api/pair', JSON.stringify({ pin, device: deviceName }))
  if (r.code !== 200) throw err(r.code, r.body)
  const o = JSON.parse(r.body)
  const saved = { id: o.id || p.id, name: o.name || p.name, address: p.address, port: p.port, token: o.token }
  await savePc(saved)
  return saved
}

/** 'A · B' 오류 → { head: 'A', tail: 'B' } (밴드 화면: 머리는 짧게 강조, 나머지는 작은 글씨) */
export function splitErr(msg) {
  const s = String(msg || '')
  const i = s.indexOf(' · ')
  return i < 0 ? { head: s, tail: '' } : { head: s.slice(0, i), tail: s.slice(i + 3) }
}

export function enc(s) { return encodeURIComponent(s) }

/** 덱 JSON → 시계에서 누를 수 있는 버튼 (Wear OS 앱 Model.kt 와 같은 규칙) */
export function deckPages(json) {
  const d = JSON.parse(json)
  return (d.pages || []).map((p, i) => ({
    id: p.id || ('p' + i), name: p.name || ('Page ' + (i + 1)),
    buttons: (p.buttons || []).map(watchButton).filter((b) => b),
    // 슬라이더 · 동작 없는 버튼 등 시계에서 못 쓰는 것 (빈 칸 제외)
    hidden: (p.buttons || []).filter((b) => (b.kind || 'button') !== 'empty' && !watchButton(b)).length
  }))
}
function watchButton(b) {
  const kind = b.kind || 'button'
  const on = kind === 'toggle' && !!b.state
  const a = b.action
  const base = {
    id: b.id, kind, on, page: null, part: null,
    label: (on && b.onLabel) || b.label || '', color: (on && b.onColor) || b.color || '#3E63DD'
  }
  if (!b.id) return null
  if (kind === 'button' || kind === 'toggle') {
    if (a && a.type === 'page') return Object.assign(base, { kind: 'page', page: a.page || null })
    if (!a && !b.doubleAction && !b.longAction && !b.tripleAction) return null
    return base
  }
  if (kind === 'folder') return b.page ? Object.assign(base, { page: b.page }) : null
  if (kind === 'dial') return b.press ? Object.assign(base, { part: 'press' }) : null
  return null
}
export function textColor(hex) {
  const h = String(hex || '').replace('#', '')
  if (h.length < 6) return '#ffffff'
  const r = parseInt(h.substr(0, 2), 16), g = parseInt(h.substr(2, 2), 16), b = parseInt(h.substr(4, 2), 16)
  return (0.299 * r + 0.587 * g + 0.114 * b) > 170 ? '#000000' : '#ffffff'
}
