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
    // code 0 = 폰이 PC 에 못 닿음. 폰이 준 이유(k)를 밴드 언어로
    let body = o.b || ''
    if (o.c === 0 && o.k === 'nopc') body = t('PC 미연결 · 폰의 DeckNow 에서 PC 를 먼저 페어링하세요', 'No PC yet · pair a PC in the DeckNow phone app first')
    else if (o.c === 0 && o.k === 'pc') body = t('폰이 PC 에 닿지 못함 · PC 의 DeckNow 와 Wi-Fi 를 확인하세요', "The phone can't reach the PC · check DeckNow on the PC and Wi-Fi")
    if (w) { delete waiting[o.id]; w({ code: o.c, body }) }
  }
  conn.onerror = () => {}
  conn.onclose = () => { for (const k in waiting) { waiting[k]({ code: 0, body: t('폰과 연결이 끊김 · 다시 눌러 보세요', 'Phone disconnected · try again') }); delete waiting[k] } }
  return conn
}

export default {
  via: 'phone',
  raw() { return Promise.resolve({ code: 0, body: t('폰의 DeckNow 앱에서 PC 를 페어링하세요', 'Pair the PC in the DeckNow phone app') }) },
  request(pc, method, path, body) {
    return new Promise((resolve) => {
      const id = seq++
      waiting[id] = resolve
      setTimeout(() => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: t('폰의 DeckNow 가 응답 없음 · 폰에서 앱을 열어 두세요', 'No answer from the phone · keep DeckNow open on the phone') }) } }, 12000)
      open().send({
        data: { id, m: method, p: path, b: body || '' },   // Xiaomi 예제처럼 객체로 (폰에는 JSON 으로 도착)
        fail: (d) => { if (waiting[id]) { delete waiting[id]; resolve({ code: 0, body: t('폰에 닿지 못함 · 폰의 DeckNow 를 열고 Notify / Mi Fitness 연결을 확인하세요', "Can't reach the phone · open DeckNow on the phone and check Notify / Mi Fitness") }) } }
      })
    })
  }
}
