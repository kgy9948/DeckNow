#!/usr/bin/env node
// DeckNow Vela 빌드: node scripts/build.js <watch|band> [--release]
//  watch : Xiaomi Watch S3/S4/S5 · Redmi Watch 5/6 — @system.fetch 로 PC 에 직접 (Wi-Fi)
//  band  : Xiaomi Smart Band 8 Pro/9/10 — 앱 네트워크가 없어 @system.interconnect 로 폰의 DeckNow 앱 경유
// 결과: work/out/DeckNow-<variant>-<버전>.rpk   (work/ 는 GitHub 에 올리지 않음)
// 작업 폴더 이름이 build · dist 면 안 됨: aiot-toolkit 이 경로에 build · dist · node_modules 가 들어간 파일을 전부 건너뜀
// 서명: ../signing/vela/{debug,release}/{private.pem,certificate.pem} 가 있으면 사용 (폰 앱과 같은 키여야 interconnect 가 됨 · 절대 공개 금지)
'use strict'
const fs = require('fs')
const path = require('path')
const { execSync } = require('child_process')

const variant = process.argv[2]
const release = process.argv.includes('--release')
// --fetch (개발용): band 화면 · JSC 그대로, 통신만 PC 직접 → 폰 없이 에뮬레이터에서 화면 점검
const fetchOnly = process.argv.includes('--fetch')
// --emu (개발용): 통신은 그대로 두고 에뮬레이터 화면 맞춤만 (폰 경유 빌드의 오류 화면 점검)
const emuFit = fetchOnly || process.argv.includes('--emu')
const net = variant === 'watch' || fetchOnly ? 'net-fetch' : 'net-phone'
if (!['watch', 'band'].includes(variant)) { console.error('usage: node scripts/build.js <watch|band> [--release]'); process.exit(2) }

const root = path.resolve(__dirname, '..')
const work = path.join(root, 'work', variant)
fs.rmSync(work, { recursive: true, force: true })
fs.mkdirSync(work, { recursive: true })
fs.cpSync(path.join(root, 'src'), path.join(work, 'src'), { recursive: true })
fs.copyFileSync(path.join(root, 'package.json'), path.join(work, 'package.json'))

// 통신 방식
fs.writeFileSync(path.join(work, 'src/common/transport.js'),
  `export { default } from './${net}.js'\n`)
fs.rmSync(path.join(work, 'src/common', net === 'net-fetch' ? 'net-phone.js' : 'net-fetch.js'))
fs.writeFileSync(path.join(work, 'src/common/variant.js'), `export default '${variant}'` + String.fromCharCode(10))

// manifest: band 는 fetch 대신 interconnect
const mf = path.join(work, 'src/manifest.json')
const m = JSON.parse(fs.readFileSync(mf, 'utf8'))
m.features = m.features.filter((f) => f.name !== 'system.fetch' && f.name !== 'system.interconnect')
m.features.unshift({ name: net === 'net-fetch' ? 'system.fetch' : 'system.interconnect' })
// 밴드 (Band 10 = 212×520 캡슐): 시계용 480 기준 화면을 360 기준으로 그려 글자 · 버튼을 키움
if (variant === 'band') m.config.designWidth = 360
// 밴드 에뮬레이터는 '100%' 를 실제 화면(212)보다 넓게 잡음 → 페이지 크기를 설계 단위로 고정 (360 × 883 = 212 × 520)
if (variant === 'band') {
  const W = 360, H = Math.round(520 * W / 212)
  const pages = path.join(work, 'src/pages')
  for (const d of fs.readdirSync(pages)) {
    const f = path.join(pages, d, 'index.ux')
    if (!fs.existsSync(f)) continue
    const css = fs.readFileSync(f, 'utf8').replace(/(\.page \{[^}]*?)width: 100%/, `$1width: ${W}px`).replace(/(\.page \{[^}]*?)height: 100%/, `$1height: ${H}px`)
      // 페이지 안의 /* @band … */ 블록 = 밴드 전용 CSS (뒤에 오므로 앞 규칙을 덮음)
      .replace(/\/\* @band ([\s\S]*?)\*\//g, '$1')
    // 에뮬레이터 (시계 이미지) 는 최상위 div 를 창 크기(466×466)로 늘림 → --fetch 점검 빌드에선 감싸서 실제 밴드 크기에 고정
    const NL = String.fromCharCode(10)
    const emu = emuFit && css.includes('<div class="page">')
      ? css.replace('<div class="page">', '<div class="emu"><div class="page">').replace(/<\/div>\s*<\/template>/, '</div></div>' + NL + '</template>')
        .replace('<style>', '<style>' + NL + '  .emu { flex-direction: column; align-items: flex-start; justify-content: flex-start; }')
      : css
    fs.writeFileSync(f, emu)
  }
}
fs.writeFileSync(mf, JSON.stringify(m, null, 2))

// 서명 키 (있으면). 밴드에 직접 설치하는 도구들은 'debug' 빌드를 받으므로 debug/ 에도 같은 (폰 앱) 키를 둠
const sign = path.join(root, '..', 'signing', 'vela')
if (fs.existsSync(sign)) fs.cpSync(sign, path.join(work, 'sign'), { recursive: true })
else console.warn('! signing/vela 없음 → 툴킷 기본(디버그) 서명. band 의 interconnect 는 폰 앱과 서명이 달라 동작하지 않음')

// 빌드 (aiot-toolkit 은 vela/node_modules 에 설치: npm install)
const aiot = path.join(root, 'node_modules', '.bin', process.platform === 'win32' ? 'aiot.cmd' : 'aiot')
if (!fs.existsSync(aiot)) { console.error('aiot-toolkit 이 없습니다. vela 폴더에서 npm install 을 먼저 실행하세요.'); process.exit(1) }
// 툴킷은 JSC 컴파일러(@aiot-toolkit/jsc)를 '프로젝트/node_modules' 에서만 찾음 → 작업 폴더에 연결
fs.symlinkSync(path.join(root, 'node_modules'), path.join(work, 'node_modules'), 'junction')
// Band 10 은 순수 JS 패키지를 못 돌림 → 밴드는 JSC 바이트코드로
execSync(`"${aiot}" ${release ? 'release' : 'build'}${variant === 'band' ? ' --enable-jsc' : ''}`, { cwd: work, stdio: 'inherit' })

const rpk = fs.readdirSync(path.join(work, 'dist')).find((f) => f.endsWith('.rpk'))
if (!rpk) { console.error('rpk 가 만들어지지 않았습니다'); process.exit(1) }
const out = path.join(root, 'work', 'out')
fs.mkdirSync(out, { recursive: true })
const dst = path.join(out, `DeckNow-${variant}${fetchOnly ? '-fetchtest' : emuFit ? '-emutest' : ''}-${m.versionName}${release ? '' : '-debug'}.rpk`)
fs.copyFileSync(path.join(work, 'dist', rpk), dst)
console.log('→', dst)
