// 한국어 / 영어 (기기 언어가 ko 면 한국어)
// Vela 는 navigator.language 가 없음 → @system.configuration.getLocale() (선언 필요 없음 · 동기). 없으면 navigator, 그래도 없으면 영어
import configuration from '@system.configuration'
let lang = 'en'
function detect() {
  let l = ''
  try { const o = configuration.getLocale(); l = (o && o.language) || '' } catch (e) {}
  // eslint-disable-next-line no-undef
  if (!l) { try { l = (typeof navigator !== 'undefined' && navigator.language) || '' } catch (e) {} }
  return String(l).toLowerCase().indexOf('ko') === 0 ? 'ko' : 'en'
}
lang = detect()

export function setLang(l) { if (l) lang = String(l).toLowerCase().indexOf('ko') === 0 ? 'ko' : 'en' }
export function t(ko, en) { return lang === 'ko' ? ko : en }
