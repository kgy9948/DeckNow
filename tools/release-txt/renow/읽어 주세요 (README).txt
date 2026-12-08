ReNow 1.0.0 — 리플레이 녹화 · 클립
====================================

[한국어]

■ 무엇인가요
  게임을 하다가 단축키를 누르면 방금 지나간 장면(기본 1분)을 저장합니다.
  클립 보관함 · 자르기 · 자동 클립 · 녹음 믹서 · 오버레이. DeckNow(태블릿 · 폰 앱)와 함께 쓰면 '클립' 탭에서 원격 저장 · 재생도 됩니다.

■ 필요한 것
  - Windows 10 (1903 이상) 또는 Windows 11, 64비트 (.NET Framework 4.8 — Windows 에 기본으로 들어 있음)
  - FFmpeg 8.1 이상 (아래)

■ 설치
  1. 이 폴더를 원하는 곳(예: C:\Program Files\ReNow 또는 %LOCALAPPDATA%\Programs\ReNow)에 둡니다.
  2. ReNow.exe 를 실행합니다. 창을 닫아도 트레이(작업 표시줄 오른쪽)에서 계속 동작합니다.
     처음 실행하면 '초기 설정' 창이 저장 폴더 · FFmpeg · 단축키 · 화질 · Windows 시작 시 실행 방식을 안내합니다.
     녹화가 PC 를 얼마나 쓸지는 녹화 탭 › '성능 프리셋'(고효율 ~ 최고 · 사용자 지정)에서 고릅니다.
  3. FFmpeg: 창 › 일반 › ffmpeg.exe 의 '자동 다운로드 (약 200MB)' 를 한 번 누릅니다
     (%LOCALAPPDATA%\ReNow\ffmpeg 에 받음). 이미 PATH 에 있으면 그대로 씁니다.
  4. 기본 저장 단축키: 창 › 저장 · 단축키 에서 확인 · 변경.

■ 화면이 작게 보이면
  창 › 일반 › 화면 배율 (PPI) 에서 80% ~ 250% 를 고르세요. Windows 배율 위에 더 곱해지며 바로 바뀌고 저장됩니다.

■ 언어
  Windows 언어를 따릅니다 (한국어가 아니면 English). 창 › 일반 › 언어 에서 바꿀 수 있습니다.

■ 지우기
  트레이 아이콘 › 종료 → 이 폴더 삭제. 설정은 %APPDATA%\ReNow, 기록 · 썸네일 · FFmpeg 는 %LOCALAPPDATA%\ReNow.
  'Windows 시작 시' 를 켰다면 먼저 끄고(일반 › Windows 시작 시 › 자동으로 실행하지 않음) 지우세요.


[English]

■ What is it
  Press a hotkey while gaming to save what just happened (1 minute by default).
  Clip library, trimming, auto clips, recording mixer, overlay. With DeckNow (tablet/phone app) you can also save and play clips remotely from its Clips tab.

■ Requirements
  - Windows 10 (1903 or later) or Windows 11, 64-bit (.NET Framework 4.8, built into Windows)
  - FFmpeg 8.1 or later (see below)

■ Setup
  1. Put this folder anywhere (e.g. C:\Program Files\ReNow or %LOCALAPPDATA%\Programs\ReNow).
  2. Run ReNow.exe. Closing the window keeps it running in the tray.
     On first launch an 'Initial setup' window asks for the save folder, FFmpeg, hotkeys, quality and how to start with Windows.
     How much of the PC recording may use is set under Recording › 'Performance preset' (Max efficiency … Max, or Custom).
  3. FFmpeg: in the window › General, press "Auto download (about 200MB)" next to ffmpeg.exe once
     (saved to %LOCALAPPDATA%\ReNow\ffmpeg). An ffmpeg.exe already on PATH is used as is.
  4. Save hotkey: see or change it under Save · hotkeys.

■ If everything looks too small
  In the window › General › Display scale (PPI), pick 80% to 250%. It multiplies the Windows scale, applies at once and is saved.

■ Language
  Follows the Windows language (English unless Korean). Change it under General › Language.

■ Uninstall
  Tray icon › Quit, then delete this folder. Settings are in %APPDATA%\ReNow; logs, thumbnails and FFmpeg in %LOCALAPPDATA%\ReNow.
  If "At Windows startup" is set, turn it off first (General › At Windows startup › Don't run automatically).
