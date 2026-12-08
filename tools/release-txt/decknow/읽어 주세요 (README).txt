DeckNow 1.0.0 + ReNow 1.0.0
===========================

[한국어]

■ 들어 있는 것
  DeckNow.exe              PC 호스트 (태블릿 · 폰과 연결: 스트림 덱, 대시보드, 미니 모니터, 리모컨, 믹서, 파일, 게임패드)
  ReNow\ReNow.exe          리플레이 녹화 · 클립 (DeckNow 의 '클립' 탭 · 덱의 리플레이 버튼이 이것을 씁니다)
  Android\DeckNow-1.0.0.apk 태블릿 · 폰 앱 (Android 8.0 이상)

■ 필요한 것
  - Windows 10 (1903 이상) 또는 Windows 11, 64비트
  - PC 와 태블릿 · 폰이 같은 Wi-Fi / 공유기에 연결되어 있을 것

■ 설치 순서
  1. 이 폴더를 통째로 원하는 곳(예: C:\DeckNow)에 둡니다. ReNow 폴더는 DeckNow.exe 옆에 그대로 두세요.
  2. DeckNow.exe 를 실행합니다.
     - ReNow 가 없으면 "지금 설치할까요?" 라고 묻습니다. '예' 를 누르면
       %LOCALAPPDATA%\Programs\ReNow 에 설치하고 시작 메뉴에 바로 가기를 만든 뒤 실행합니다.
     - 처음 실행할 때 Windows 방화벽 창이 뜨면 '개인 네트워크' 에서 허용하세요.
       (놓쳤다면 DeckNow 창의 'Windows 방화벽에서 허용…' 버튼)
     - 처음 실행하면 '초기 설정' 창이 떠서 방화벽 · ReNow · Windows 시작 시 실행 방식(창 / 최소화+알림 / 최소화만) ·
       태블릿 연결 PIN 을 차례로 안내합니다. 나중에 창 위쪽 '처음이신가요?' 로 다시 열 수 있습니다.
  3. 태블릿 · 폰에 Android\DeckNow-1.0.0.apk 를 옮겨 설치합니다
     ('출처를 알 수 없는 앱 설치' 허용이 필요할 수 있습니다).
  4. 앱을 열고 목록에서 이 PC 를 고른 뒤, DeckNow 창에 보이는 PIN 을 입력하면 연결됩니다.
     (앱도 처음 열면 언어 · 테마 · 메뉴 · 성능 프리셋 · PC 연결을 차례로 안내합니다.)
  5. 성능 프리셋(고효율 ~ 최고 · 사용자 지정)은 DeckNow 창의 '성능 프리셋' 카드나 앱 설정에서 고릅니다.

■ 화면 스트리밍 · 녹화에 쓰는 FFmpeg
  FFmpeg 는 함께 들어 있지 않습니다. ReNow 창 › 일반 › ffmpeg.exe 의 '자동 다운로드 (약 200MB)' 를 한 번 누르면
  %LOCALAPPDATA%\ReNow\ffmpeg 에 받아지고, DeckNow 의 미니 모니터도 같은 파일을 씁니다.
  (이미 PATH 에 ffmpeg.exe 가 있으면 그것을 씁니다)

■ 언어
  PC: Windows 언어를 따릅니다 (한국어가 아니면 English). 앱: 설정 › 언어 · Language.

■ 지우기
  DeckNow: 폴더를 지우면 됩니다 (설정은 %APPDATA%\PCLink).
  ReNow: 트레이 아이콘 › 종료 → %LOCALAPPDATA%\Programs\ReNow 폴더 삭제 (설정은 %APPDATA%\ReNow, 기록 · FFmpeg 는 %LOCALAPPDATA%\ReNow).


[English]

■ What's inside
  DeckNow.exe               PC host for the tablet/phone app (stream deck, dashboard, mini monitor, remote, mixer, files, gamepad)
  ReNow\ReNow.exe           Replay recording and clips (used by DeckNow's Clips tab and deck replay buttons)
  Android\DeckNow-1.0.0.apk Tablet/phone app (Android 8.0 or later)

■ Requirements
  - Windows 10 (1903 or later) or Windows 11, 64-bit
  - The PC and the tablet/phone on the same Wi-Fi / router

■ Setup
  1. Put this whole folder anywhere (e.g. C:\DeckNow). Keep the ReNow folder next to DeckNow.exe.
  2. Run DeckNow.exe.
     - If ReNow isn't installed, DeckNow asks "Install it now?". Yes installs it to
       %LOCALAPPDATA%\Programs\ReNow, adds a Start-menu shortcut and launches it.
     - If Windows Firewall asks, allow it on private networks
       (or use the "Allow in Windows Firewall…" button in the DeckNow window later).
     - On first launch an 'Initial setup' window walks you through firewall, ReNow, how to start with Windows
       (window / minimized + notice / minimized quietly) and the tablet PIN. Reopen it with 'New here?' at the top.
  3. Copy Android\DeckNow-1.0.0.apk to the tablet/phone and install it
     (you may need to allow installing unknown apps).
  4. Open the app, pick this PC from the list and enter the PIN shown in the DeckNow window.
     (The app also opens a first-run setup: language, theme, menu, performance preset, PC connection.)
  5. Pick a performance preset (Max efficiency … Max, or Custom) in the DeckNow window's 'Performance preset' card or in the app settings.

■ FFmpeg (screen streaming and recording)
  FFmpeg is not included. In the ReNow window › General, press "Auto download (about 200MB)" once: it goes to
  %LOCALAPPDATA%\ReNow\ffmpeg, and DeckNow's mini monitor uses the same file.
  (An ffmpeg.exe already on PATH is used as is.)

■ Language
  PC: follows the Windows language (English unless Korean). App: Settings › 언어 · Language.

■ Uninstall
  DeckNow: delete the folder (settings in %APPDATA%\PCLink).
  ReNow: tray icon › Quit, then delete %LOCALAPPDATA%\Programs\ReNow (settings in %APPDATA%\ReNow, logs and FFmpeg in %LOCALAPPDATA%\ReNow).
