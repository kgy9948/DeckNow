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
if (!['watch', 'band'].includes(variant)) { console.error('usage: node scripts/build.js <watch|band> [--release]'); process.exit(2) }

const root = path.resolve(__dirname, '..')
const work = path.join(root, 'work', variant)
fs.rmSync(work, { recursive: true, force: true })
fs.mkdirSync(work, { recursive: true })
fs.cpSync(path.join(root, 'src'), path.join(work, 'src'), { recursive: true })
fs.copyFileSync(path.join(root, 'package.json'), path.join(work, 'package.json'))

// 통신 방식
fs.writeFileSync(path.join(work, 'src/common/transport.js'),
  `export { default } from './${variant === 'watch' ? 'net-fetch' : 'net-phone'}.js'\n`)
fs.rmSync(path.join(work, 'src/common', variant === 'watch' ? 'net-phone.js' : 'net-fetch.js'))

// manifest: band 는 fetch 대신 interconnect
const mf = path.join(work, 'src/manifest.json')
const m = JSON.parse(fs.readFileSync(mf, 'utf8'))
m.features = m.features.filter((f) => f.name !== 'system.fetch' && f.name !== 'system.interconnect')
m.features.unshift({ name: variant === 'watch' ? 'system.fetch' : 'system.interconnect' })
fs.writeFileSync(mf, JSON.stringify(m, null, 2))

// 서명 키 (있으면)
const sign = path.join(root, '..', 'signing', 'vela')
if (fs.existsSync(sign)) fs.cpSync(sign, path.join(work, 'sign'), { recursive: true })
else console.warn('! signing/vela 없음 → 툴킷 기본(디버그) 서명. band 의 interconnect 는 폰 앱과 서명이 달라 동작하지 않음')

// 빌드 (aiot-toolkit 은 vela/node_modules 에 설치: npm install)
const aiot = path.join(root, 'node_modules', '.bin', process.platform === 'win32' ? 'aiot.cmd' : 'aiot')
if (!fs.existsSync(aiot)) { console.error('aiot-toolkit 이 없습니다. vela 폴더에서 npm install 을 먼저 실행하세요.'); process.exit(1) }
execSync(`"${aiot}" ${release ? 'release' : 'build'}`, { cwd: work, stdio: 'inherit' })

const rpk = fs.readdirSync(path.join(work, 'dist')).find((f) => f.endsWith('.rpk'))
if (!rpk) { console.error('rpk 가 만들어지지 않았습니다'); process.exit(1) }
const out = path.join(root, 'work', 'out')
fs.mkdirSync(out, { recursive: true })
const dst = path.join(out, `DeckNow-${variant}-${m.versionName}${release ? '' : '-debug'}.rpk`)
fs.copyFileSync(path.join(work, 'dist', rpk), dst)
console.log('→', dst)
