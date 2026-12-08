// 'band' variant: 밴드는 앱이 인터넷을 못 씀 → 폰의 DeckNow 앱이 PC 로 대신 보냄 (@system.interconnect).
// 메시지 = Wear OS '폰 경유' 와 같은 JSON + id:  {id, m, p, b}  →  {id, c, b}   (c = HTTP 코드, 0 = 폰이 PC 에 못 닿음)
// 폰 쪽: Xiaomi 웨어러블 서드파티 SDK 로 받은 메시지를 android/app watch/WatchRelay.handle 로 넘긴다 (패키지 이름 · 서명이 같아야 함).
import interconnect from '@system.interconnect'
import { t } from './i18n.js'

let conn = null
let seq = 1
const waiting = {}

function open() {
  if (conn) return conn
  conn = interconnect.instance()
  conn.onmessage = (msg) => {
    // 폰이 보낸 바이트(JSON) → 문자열로 오거나, 펌웨어에 따라 객체로 옴
    let o = msg && msg.data
    if (typeof o === 'string') { try { o = JSON.parse(o) } catch (e) { return } }
    if (!o || typeof o !== 'object') return
    const w = waiting[o.id]
    if (w) { delete waiting[o.id]; w({ code: o.c, body: o.b || '' }) }
  }
  conn.onerror = () => {}
  conn.onclose = () => { for (const k in waiting) { waiting[k]({ code: 0, body: t('폰과 연결이 끊겼습니다', 'Phone disconnected') }); delete waiting[k] } }
  return conn
}

export default {
  via: 'phone',
  raw() { return Promise.resolve({ code: 0, body: 'Pair the PC in the DeckNow phone app' }) },
  request(pc, method, path, body) {
    return new Promise((resolve) => {
      const id = seq++
      waiting[id] = resolve
      setTimeout(() => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: t('폰의 DeckNow 앱이 응답하지 않습니다', 'No answer from the DeckNow phone app') }) } }, 12000)
      open().send({
        data: { id, m: method, p: path, b: body || '' },   // Xiaomi 예제처럼 객체로 (폰에는 JSON 으로 도착)
        fail: (d) => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: t('폰에 못 보냄: ', 'Could not reach the phone: ') + ((d && d.data) || (d && d.code) || '') }) } }
      })
    })
  }
}
