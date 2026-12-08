// 한국어 / 영어 (기기 언어가 ko 면 한국어)
let lang = 'en'
try {
  // Vela: navigator.language 가 없으면 영어
  // eslint-disable-next-line no-undef
  const l = (typeof navigator !== 'undefined' && navigator.language) || ''
  if (String(l).toLowerCase().indexOf('ko') === 0) lang = 'ko'
} catch (e) {}

export function setLang(l) { if (l) lang = String(l).toLowerCase().indexOf('ko') === 0 ? 'ko' : 'en' }
export function t(ko, en) { return lang === 'ko' ? ko : en }
