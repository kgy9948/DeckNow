// 'band' variant: 밴드는 앱이 인터넷을 못 씀 → 폰의 DeckNow 앱이 PC 로 대신 보냄 (@system.interconnect).
// 메시지 = Wear OS '폰 경유' 와 같은 JSON + id:  {id, m, p, b}  →  {id, c, b}   (c = HTTP 코드, 0 = 폰이 PC 에 못 닿음)
// 폰 쪽: Xiaomi 웨어러블 서드파티 SDK 로 받은 메시지를 android/app watch/WatchRelay.handle 로 넘긴다 (패키지 이름 · 서명이 같아야 함).
import interconnect from '@system.interconnect'

let conn = null
let seq = 1
const waiting = {}

function open() {
  if (conn) return conn
  conn = interconnect.instance()
  conn.onmessage = (msg) => {
    let o = null
    try { o = JSON.parse(msg.data) } catch (e) { return }
    const w = waiting[o.id]
    if (w) { delete waiting[o.id]; w({ code: o.c, body: o.b || '' }) }
  }
  conn.onerror = () => {}
  conn.onclose = () => { for (const k in waiting) { waiting[k]({ code: 0, body: 'phone disconnected' }); delete waiting[k] } }
  return conn
}

export default {
  via: 'phone',
  raw() { return Promise.resolve({ code: 0, body: 'Pair the PC in the DeckNow phone app' }) },
  request(pc, method, path, body) {
    return new Promise((resolve) => {
      const id = seq++
      waiting[id] = resolve
      setTimeout(() => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: 'phone timeout' }) } }, 12000)
      open().send({
        data: JSON.stringify({ id, m: method, p: path, b: body }),
        fail: (d) => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: 'phone: ' + ((d && d.data) || 'send failed') }) } }
      })
    })
  }
}
