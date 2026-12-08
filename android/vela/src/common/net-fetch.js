// 'watch' variant: 시계가 Wi-Fi 로 PC 에 직접 HTTP (@system.fetch — Watch S3/S4/S5, Redmi Watch 5/6)
import fetch from '@system.fetch'

function raw(method, url, body, token) {
  return new Promise((resolve) => {
    const header = { 'Content-Type': 'application/json; charset=utf-8' }
    if (token) header.Authorization = 'Bearer ' + token
    fetch.fetch({
      url, method, header, data: method === 'GET' ? undefined : (body || ''), responseType: 'text',
      success: (r) => resolve({ code: r.code, body: typeof r.data === 'string' ? r.data : JSON.stringify(r.data) }),
      // HTTP 4xx/5xx 도 fail 로 옴 (code = HTTP 상태) → 상태를 살려야 PIN 오류 (403) 를 알아봄
      fail: (data, code) => resolve({ code: code >= 100 && code < 600 ? code : 0, body: String(data || ('fetch ' + code)) })
    })
  })
}

export default {
  via: 'direct',
  raw: (method, url, body) => raw(method, url, body, null),
  request(pc, method, path, body) {
    if (!pc) return Promise.resolve({ code: 0, body: 'No paired PC' })
    return raw(method, 'http://' + pc.address + ':' + pc.port + path, body, pc.token)
  }
}
