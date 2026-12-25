<div align="center">

<img src="docs/images/logo.png" width="96" alt="TapDeck">

# TapDeck

(옛 이름: DeckNow · formerly DeckNow)

**폰 · 태블릿을 PC의 컨트롤 데크로: 스트림 덱 · PC 상태 · 볼륨 믹서 · 리모컨 · 미니 모니터**
*Turn an Android tablet or phone (or a spare monitor) into a control deck for your Windows PC*

![Windows](https://img.shields.io/badge/Windows-10%201903%2B%20%7C%2011-0078D4?logo=windows&logoColor=white)
![Android](https://img.shields.io/badge/Android-8.0%2B-3DDC84?logo=android&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Kotlin](https://img.shields.io/badge/Kotlin-Compose-7F52FF?logo=kotlin&logoColor=white)
![License](https://img.shields.io/badge/license-MIT-green)
![Made with Claude](https://img.shields.io/badge/made%20with-Claude%20Code-D97757)
![Version](https://img.shields.io/badge/version-1.9.3-orange)

<img src="docs/images/tab_deck.png" width="85%" alt="TapDeck 덱">

**[🌐 웹사이트](https://kgy9948.github.io/TapDeck/)** · **[⬇ 다운로드](https://github.com/kgy9948/TapDeck/releases/latest)**

[기능](#-기능) · [스크린샷](#-스크린샷) · [설치](#-설치) · [직접 빌드](#%EF%B8%8F-직접-빌드) · [변경 사항](host/CHANGELOG.md) · [English](#-english)

</div>

> [!NOTE]
> **AI로 만든 프로젝트입니다.** 이 앱의 코드 · 문서 · 웹사이트는 Anthropic의 AI 모델 **Claude(Claude Code)**를 사용해 만들었고, 작성자가 방향을 정하고 직접 써 보며 다듬었습니다.
> *Built with AI: the code, docs and website were created with Claude (Claude Code) by Anthropic, directed and tested by the author.*

PC에는 트레이에 상주하는 **TapDeck.exe**를, 태블릿 · 폰에는 **TapDeck 앱**을 설치하고 PIN을 한 번 입력하면 됩니다.
태블릿이 없으면 PC의 보조 모니터를 그대로 덱으로 쓰는 **서브 모니터 모드**도 있습니다.

---

## ✨ 기능

| | |
|---|---|
| 🎛️ **스트림 덱** | 버튼 · 토글 · 폴더 · 슬라이더 · 다이얼 · 길게 누르기. 단축키, 앱 실행 (버튼 하나로 여러 프로그램 한꺼번에), 미디어, OBS 장면 · 녹화 · 방송, 사운드 재생 |
| 💡 **실제 상태 · 화면 조각** | 마이크 · 녹화 · 조명 · 빌드의 지금 상태로 버튼 모양이 바뀌고, PC 창의 한 부분을 버튼에 그대로 띄워 누르면 그 자리를 클릭 |
| 🔀 **흐름 · 상황 덱** | '될 때까지 기다리기 · 조건 · 반복' 이 있는 여러 단계를 한 단계씩 시험. 앞 창 · 시간 · 기기에 맞는 페이지로 바뀌고 까닭을 보여 줌 |
| ↩️ **되돌리기 · 비교 · 서랍** | 덱 편집을 한 번에 되돌리고 예전 덱이나 다른 프리셋과 비교. 모니터 · 리모컨 화면에서도 가장자리에서 덱을 꺼냄 |
| 📊 **PC 상태** | CPU · GPU · RAM · 온도 · 네트워크 대시보드. 테마마다 그 OS의 작업 관리자처럼 그려짐 |
| 🔊 **볼륨 믹서** | 전체 · 마이크 · 앱별 볼륨과 소리 막대, 지금 재생 중 · 앨범 아트 |
| 🎙️ **TapDeck 마이크** | 버튼 하나로 가상 케이블(VB-Audio 의 기부형 [VB-CABLE](https://vb-audio.com/Cable/), 공식 사이트에서 받아 VB 설치 창으로 설치 · TapDeck 에 들어 있지 않음) 설치 → 이름 'TapDeck'. 마이크 여러 개 + 사운드보드를 섞어 Discord · 게임 · OBS 마이크로, 같이 듣기(출력 여러 개), 태블릿을 PC 스피커로, 음성 변조 9가지 + 사용자 지정 (기본 끔) |
| 🖱️ **리모컨** | 터치패드 · 키보드 · 게임패드 |
| ⌚ **시계 앱** | Wear OS 시계에서 덱 · 지금 재생 중 · 크라운으로 PC 볼륨 · 사운드보드 · 빠른 동작. Wi-Fi 로 PC 에 직접, 또는 폰의 TapDeck 앱 경유 ([아래](#-시계-앱)) |
| 🖥️ **미니 모니터 · 가상 모니터** | NVENC / AMF / QSV 하드웨어 인코딩 화면 보기, Virtual Display Driver로 진짜 두 번째 모니터처럼 |
| 📁 **파일 · 클립보드** | PC ↔ 태블릿 파일 보내기, 클립보드 주고받기 |
| 🎬 **Rewynd 연동** | 리플레이 저장 · 클립 재생 · 녹음 믹서 (따로 설치한 [Rewynd](https://github.com/kgy9948/Rewynd) 와 자동 연결) |
| 🧩 **Now 앱 연동** | PC 에 설치된 모든 Now 앱을 자동으로 찾아 열고, 알람 · 메모리 정리 · 복사한 링크 받기 · 영상 자르기 · 파일 보내기 같은 동작을 'Now 앱' 탭과 덱 버튼으로 실행. 창 앞으로 · 최소화 · 닫기는 모든 앱에서 |
| 🪟 **서브 모니터 모드** | 보조 모니터에 덱 · PC 상태 · 미디어 · 시계(5가지) · 알림 · Rewynd. 누르면 포커스를 뺏지 않아 단축키가 게임으로 그대로 감. 번인 방지 · 화면 보호기 · 세로 모니터 · 게임 중 절약 |
| 🎨 **테마 12종** | 심플 · Windows 11 · 10 · 7 · XP · macOS · Ubuntu 풍, 밝게/어둡게. 글꼴 · 글자 크기(80–150%) |
| 🌐 **연결** | 같은 Wi-Fi에서 자동 검색 + PIN 페어링 (폰이 연결하려고 하면 PC 에 PIN 과 함께 알림), Tailscale · ZeroTier 같은 VPN 주소로 자동 전환, Wake-on-LAN으로 PC 깨우기 |
| ⚙️ **성능 프리셋 7단계** | 고효율 ~ 최고 · 사용자 지정: 화면 상한 · 갱신 간격 · 우선순위 · 전원 관리를 한 번에 |
| 🔒 **부팅 직후 잠금 화면** | 작업 스케줄러(SYSTEM · 컴퓨터를 시작할 때)에 등록하면 로그인 전 잠금 화면부터 폰/태블릿으로 조작 |
| 🐞 **버그 리포트 · 문의 · 후원** | 홈에서 개인정보를 가린 로그 ZIP 과 요약 메일을 만들고, 이메일 · X · 후원으로 바로 갑니다. 마이크 화면은 목소리 울림 원인(Windows '이 장치로 듣기')을 찾아 알려 줌 |

---

## 📸 스크린샷

**태블릿 앱**

| 덱 | PC 상태 |
|:-:|:-:|
| <img src="docs/images/tab_deck.png" width="440"> | <img src="docs/images/tab_stats.png" width="440"> |
| **믹서** | **리모컨** |
| <img src="docs/images/tab_mixer.png" width="440"> | <img src="docs/images/tab_remote.png" width="440"> |
| **미니 모니터** | **실제 상태 · 화면 조각** (1.9) |
| <img src="docs/images/tab_monitor.png" width="440"> | <img src="docs/images/tab_live.png" width="440"> |

**서브 모니터 모드**

| 덱 | PC 상태 |
|:-:|:-:|
| <img src="docs/images/sub_deck.png" width="440"> | <img src="docs/images/sub_stats.png" width="440"> |
| **아날로그 시계** | **플립 시계** |
| <img src="docs/images/sub_clock_analog.png" width="440"> | <img src="docs/images/sub_clock_flip.png" width="440"> |
| **클래식(XP) 테마** | |
| <img src="docs/images/sub_deck_classic.png" width="440"> | |

**PC 창**

| 테마 | 서브 모니터 설정 |
|:-:|:-:|
| <img src="docs/images/pc_theme.png" width="440"> | <img src="docs/images/pc_submon.png" width="440"> |

---

## ⌚ 시계 앱

Wear OS 시계용 TapDeck (`android/wear`). 원형 · 사각 화면 모두 맞춥니다.

| 홈 · 연결 | 덱 | 미디어 · 볼륨 | PIN 페어링 |
|:-:|:-:|:-:|:-:|
| <img src="docs/images/watch_home.png" width="190"> | <img src="docs/images/watch_deck.png" width="190"> | <img src="docs/images/watch_media.png" width="190"> | <img src="docs/images/watch_pair.png" width="190"> |

- **PC 에 직접**: 시계가 Wi-Fi 로 PC 를 찾고(또는 주소 입력) 태블릿처럼 PIN 으로 페어링. 폰이 없어도 됩니다. Wi-Fi 는 앱을 연 동안만 씁니다.
- **폰 경유**: 시계가 집 Wi-Fi 에 없으면 블루투스로 폰의 TapDeck 앱을 거쳐 PC 로 (폰 앱이 PC 와 페어링돼 있어야 함). 폰은 덱 · 미디어 · 볼륨 · 사운드보드 · 리플레이 · 잠금/모니터 끄기/절전만 전달하고 종료 · 파일 같은 다른 API 는 막습니다.
- **자동**(기본): 직접 → 폰 순서로 시도하고, 마지막에 된 길을 먼저 씁니다.
- 화면: 덱(버튼 · 토글 · 폴더 · 다이얼 누르기, 슬라이더는 태블릿 전용) · 미디어(크라운 · 베젤로 볼륨, 숫자를 눌러 음소거) · 사운드보드 · 빠른 동작(리플레이 저장 · 음소거 · PC 잠금 · 모니터 끄기 · 절전은 두 번 눌러 확인).

| 시계 · 밴드 | 지원 |
|---|---|
| Wear OS 3+ (Galaxy Watch 4 이후, Pixel Watch, Xiaomi Watch 2 / 2 Pro, TicWatch 등) | ✅ `TapDeck-Wear-<버전>.zip` |
| Xiaomi Smart Band 8 Pro · 9 · 9 Pro · 10 | ✅ `TapDeck-Band-<버전>.rpk` (Mi Fitness 또는 Notify for Xiaomi → 폰의 TapDeck 앱 → PC). 실제 Band 10 + Galaxy 폰(Notify)에서 동작 확인 |
| Xiaomi Watch S3 · S4 · S5, Redmi Watch 5 · 6 (Xiaomi Vela) | 🧪 `TapDeck-Watch-<버전>.rpk` (PC 직접 연결). Xiaomi 의 Vela 에뮬레이터에서 시험함, 실제 시계는 아직 |
| Mi Band 7 이하, Mi Watch Color · S1 · Lite | ❌ 서드파티 앱을 설치할 수 없음 |

### 시계 · 밴드에 설치하고 페어링하기

파일은 모두 [Releases](https://github.com/kgy9948/TapDeck/releases/latest) 에 있습니다. 폰 앱 › 설정 › **워치 · 밴드** 에도 같은 안내와 받기 버튼이 있습니다.

| | 설치 | 페어링 |
|---|---|---|
| ⌚ **Wear OS** | 시계 › 설정 › 개발자 옵션 › 'ADB 디버깅' · '무선 디버깅' 켜기 → PC 에서 `adb connect <시계 주소>` → zip 을 풀고 `adb install TapDeck-Wear-<버전>.apk` | **PC 직접**: 시계의 TapDeck › 연결 › PC 고르기 → PC 의 TapDeck 창에 나온 6자리 PIN (같은 Wi-Fi). **폰 경유**: 폰의 TapDeck 이 PC 에 연결돼 있으면 PIN 없이 폰을 거쳐 그 PC 를 씀 (같은 버전 · 같은 서명의 폰 앱) |
| 📿 **샤오미 밴드** | 밴드를 Mi Fitness 나 Notify for Xiaomi 에 연결. Notify: 기기 › 서드파티 앱 에서 `TapDeck-Band-<버전>.rpk` 업로드. Mi Fitness: AstroBox 같은 설치 도구로 넣음 (샤오미 스토어에는 없음) | PIN 없음. 폰의 TapDeck 을 PC 에 연결해 두면 밴드가 Mi Fitness (또는 Notify) → 폰 → PC 로 이어짐. 처음 한 번 그 앱이 기기 권한을 물음. 쓰는 동안 폰 앱이 켜져 있어야 함 (릴리스 APK 에 밴드 연결 포함) |
| ⌚ **샤오미 워치 (Vela)** | AIoT-IDE(Watch S4) 나 AstroBox 같은 설치 도구로 `TapDeck-Watch-<버전>.rpk` 를 넣음 | 시계의 TapDeck › 연결 › PC 주소 입력 → PC 의 TapDeck 창에 나온 6자리 PIN (같은 Wi-Fi) |

직접 빌드: `./gradlew :wear:assembleRelease` (Wear OS) · `cd android/vela; npm install; node scripts/build.js band --release` (샤오미, `BUILD.md`).

---

## 📦 설치

모든 파일은 **[Releases](https://github.com/kgy9948/TapDeck/releases/latest)**에 있습니다.

| 파일 | 내용 |
|---|---|
| `TapDeck-<버전>-Setup.exe` | 설치 프로그램: TapDeck + 폰/태블릿 APK, 시작 메뉴 · 앱 목록 등록 |
| `TapDeck-<버전>-Portable.zip` | 설치 없이 바로 실행 (`TapDeck.exe`) |
| `TapDeck-<버전>.apk` | 안드로이드 폰 · 태블릿 앱 (폰은 세로 · 가로 모두) |
| `TapDeck-Wear-<버전>.zip` | Wear OS 시계 앱 (zip 안의 apk 를 시계에 설치) |
| `TapDeck-Band-<버전>.rpk` · `TapDeck-Watch-<버전>.rpk` | 샤오미 스마트 밴드 · 샤오미 워치(Vela) 앱 |

1. PC에서 `Setup.exe` 실행 → '나만'(관리자 권한 없이) 또는 '모든 사용자'
2. 처음 켜면 언어 · 테마 → 방화벽 허용 → 화면 스트리밍(FFmpeg) → Windows 시작 시 실행 → 폰/태블릿 연결(PIN) 순서로 안내합니다
3. 폰이나 태블릿에 APK 설치 ('출처를 알 수 없는 앱' 허용이 필요할 수 있음)
4. 앱에서 PC를 고르고 TapDeck 창에 보이는 PIN 입력

> [!TIP]
> Windows SmartScreen이 막으면 **추가 정보 → 실행**을 누르세요. 코드 서명 인증서가 없는 개인 프로젝트입니다. 방화벽 창이 뜨면 '개인 네트워크'에서 허용하세요.

**필요한 것**: Windows 10 (1903+) / 11 64비트 · Android 8.0+ · PC와 태블릿이 같은 공유기(또는 VPN) · 미니 모니터용 FFmpeg (TapDeck › 연동 · 파일 › FFmpeg 받기) · 게임 스트리밍은 선택으로 Sunshine / Apollo

**지우기**: Windows 설정 › 앱 › TapDeck › 제거 (사용자 데이터 유지 / 전부 삭제 / 다시 설치). 포터블은 폴더만 지우면 됩니다 (설정: `%APPDATA%\PCLink`).
명령줄 설치: `/S` 조용히 · `/allusers` · `/D=폴더` · `/noapk`

---

## 🛠️ 직접 빌드

```powershell
git clone https://github.com/kgy9948/TapDeck.git
cd TapDeck

# PC 호스트 (.NET 10 SDK) → dist\host\TapDeck.exe (단일 파일)
dotnet publish host/PcLinkHost.csproj -c Release -o dist/host

# 안드로이드 앱 (JDK 17 + Android SDK 35)
cd android
./gradlew assembleDebug          # 태블릿 · 폰 앱 + 시계 앱
./gradlew :wear:assembleDebug    # 시계 앱만
```

- 릴리스 서명 키(`android/signing/keystore.properties`)는 저장소에 없습니다. 없으면 debug 키로 서명합니다.
- Rewynd는 별도 저장소입니다: [kgy9948/Rewynd](https://github.com/kgy9948/Rewynd). TapDeck 은 Rewynd 를 설치하지 않고, 이 PC 에 있으면 연결만 합니다.
- 설치 프로그램 · 포터블 묶기: `tools/build.ps1` → `tools/package.ps1` (.NET SDK + Python 3).

| 폴더 | 내용 |
|---|---|
| `host/` | PC 앱 (.NET 10, WinForms + ASP.NET Core) |
| `android/` | 폰 · 태블릿 앱 (Kotlin, Jetpack Compose) |
| `android/wear/` | Wear OS 시계 앱 (Compose for Wear OS) |
| `android/vela/` | Xiaomi Vela 시계 · 밴드 앱 (quick app · 빌드 방법은 `BUILD.md`) |
| `installer/` | 설치 프로그램 껍데기 (.NET Framework) + `make_setup.py` |
| `branding/` | 로고 · 아이콘 원본 |
| `tools/` | 빌드 · 배포 스크립트, 배포 파일에 넣는 설명서 |
| `docs/` | 웹사이트 (GitHub Pages) |

> 게임 스트리밍 탭은 PC의 Sunshine / Apollo 상태를 보여 주고 GNow · Moonlight · Artemis를 엽니다. GNow(Artemis/Moonlight 포크, GPLv3)는 이 저장소와 릴리스에 들어 있지 않습니다.

---

### Now 앱이 TapDeck 에 동작 알려 주기 (`decknow.json`)

Now 앱의 실행 파일 옆에 `decknow.json` 을 두면 TapDeck 을 고치지 않아도 그 앱의 동작이 'Now 앱' 화면과 덱 편집기에 나옵니다. 그 앱의 명령줄(`앱.com`, 없으면 `앱.exe`)만 실행합니다.

```json
{
  "desc": "문서 편집기", "desc_en": "Document editor", "color": "#2F6FDE", "icon": "document",
  "ops": [
    { "id": "pdf", "label": "PDF 로 저장", "label_en": "Save as PDF", "icon": "save",
      "params": [ { "key": "file", "label": "문서", "label_en": "Document", "hint": "D:\\문서\\a.docx" } ],
      "args": ["pdf", "{file}", "{file:.pdf}"] }
  ]
}
```

- `args`: `{칸}` 은 적은 값, `{칸:.pdf}` 는 그 파일 옆의 새 `.pdf` (있는 파일은 덮지 않음), `{칸:.{형식칸}}` 은 형식을 다른 칸에서. `["--to", "{to}"]` 처럼 묶으면 칸이 비었을 때 통째로 뺍니다
- 동작 옵션 (모두 `true`/`false`): `show` 결과 글 보기 · `confirm` 한 번 더 묻기 · `admin` 관리자 권한 · `tray` 앱이 꺼져 있으면 알림 영역으로 켜기 · `gui` 창을 여는 명령 (끝나기를 기다리지 않음). 칸에는 `optional`

## 🌍 English

TapDeck turns an Android tablet or phone into a control deck for your Windows PC: a stream deck (buttons, toggles, folders, sliders, dials), a PC stats dashboard, a per-app volume mixer, a remote touchpad, keyboard and gamepad, a hardware-encoded mini monitor and virtual display, file and clipboard transfer, and [Rewynd](https://github.com/kgy9948/Rewynd) replay clips. **TapDeck mic** installs a virtual cable with one button ([VB-CABLE](https://vb-audio.com/Cable/), VB-Audio donationware, downloaded from the official site and installed with VB-Audio's own setup window; not bundled) and names it 'TapDeck': several mics plus the soundboard go into one mic for Discord, games or OBS, with extra monitor outputs, a tablet-as-PC-speaker mode and a voice changer (off by default). A **Wear OS watch app** puts the deck, now playing with crown volume, the soundboard and quick actions on your wrist, talking to the PC over Wi-Fi or through the TapDeck phone app over Bluetooth; Xiaomi Smart Band 8 Pro–10 (through Mi Fitness or Notify for Xiaomi and the phone app) and Xiaomi Vela watches get their own app too. The watch and band files are on Releases, and the phone app's Settings › Watch · band explains installing and pairing. Phones work upright or sideways. No tablet? **Sub-monitor mode** turns a secondary monitor into the same deck, with clocks, notifications, burn-in protection and screensavers.

**New in 1.9**: buttons follow the real state (microphone, recording, a light, a build), a **window piece** puts a live part of a PC window on a button and a tap clicks that spot, **flows** wait, check and repeat and can be tested step by step, the **situation deck** picks the page by window, time and device and says why, every deck edit can be undone and compared, and the **deck drawer** slides out over the monitor and remote screens. The new features need 1.9 on both the PC and the phone; everything else works with one of them on 1.8.

Pair once with a PIN on the same Wi-Fi (the PC pops up a notification with the PIN when a phone tries to connect). TapDeck also shares VPN addresses (Tailscale, ZeroTier), switches between LAN and VPN automatically, and can wake the PC with Wake-on-LAN. 12 themes (Windows 11/10/7/XP, macOS and Ubuntu styles, light and dark), Korean and English UI.

**Install**: run `TapDeck-<version>-Setup.exe` from [Releases](https://github.com/kgy9948/TapDeck/releases/latest) (or unzip the portable build), install the APK on the tablet, and enter the PIN shown on the PC. Requires Windows 10 1903+/11 (64-bit) and Android 8.0+.

**Build**: `dotnet publish host/PcLinkHost.csproj -c Release -o dist/host` (.NET 10 SDK) and `cd android && ./gradlew assembleDebug` (JDK 17, Android SDK 35).

---

## 📄 라이선스

[MIT](LICENSE) © 2026 kgy9948 · 사용한 오픈소스: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)

Windows, macOS, Ubuntu, OBS Studio, Tailscale, Discord, Stream Deck은 각 소유자의 상표이며, 이 프로젝트는 그들과 관련이 없습니다.
