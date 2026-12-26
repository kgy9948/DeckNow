# TapDeck 변경 내역

## 1.9.4 (2026-12-26) — Android 개발자 확인 안내 · Android developer verification notice
- **Android 1.9.4**: 앱을 켜면 Google 의 'Android 개발자 확인' 제도를 알려 주는 안내가 나옵니다. 이번만 닫기 · 다음 업데이트까지 닫기 · 평생 보지 않기 중에서 고르고, 설정에서 다시 볼 수 있습니다
- PC 는 버전 번호만 바뀌었습니다

---
- **Android 1.9.4**: A notice about Google's Android developer verification appears when the app opens. Close it once, until the next update or for good; Settings can bring it back
- PC: only the version number changed

## 1.9.3 (2026-12-26) — 키보드에 가리던 칸 · Fields behind the keyboard
- **폰을 가로로 쓸 때 화상 키보드가 적는 칸과 단추를 가리지 않습니다.** PC 주소와 PIN 은 키보드의 이동 키로 바로 연결합니다.
- 연결이 끊긴 채 '보내기' 를 누르면 적은 글이 사라지지 않고 알려 줍니다 (리모컨 · 모니터의 글자 입력).
- PC 창의 카드 설명이 길면 끝을 자르지 않고 줄을 나눕니다.
- 버그 리포트는 띄어쓰기나 쉼표가 든 비밀번호도 전부 가립니다.

---
- **In landscape the on-screen keyboard no longer covers the field and its button.** For the PC address and the PIN, the keyboard's Go key connects right away.
- Pressing Send without a connection keeps your text and tells you (Remote and Monitor text input).
- Long card descriptions in the PC window wrap instead of being cut off.
- Bug reports now hide the whole password, even with spaces or commas in it.

## 1.9.2 (2026-12-25) — 잃어버리지 않게 · Nothing gets lost
- **16 MB 보다 큰 파일도 PC 로 보내집니다** (폰 › 파일). 지금까지는 실패하고 반쪽 파일이 남았습니다.
- **PC 와 폰에서 덱을 함께 고쳐도 둘 다 남습니다.** 나중에 저장한 쪽이 다른 쪽을 지우던 것을 고쳤습니다. 같은 버튼을 둘 다 고쳤으면 나중에 저장한 것이 남습니다. (PC 와 폰 모두 1.9.2 일 때)
- **폰에서 고친 덱을 잃지 않습니다.** 고치는 동안 PC 연결이 끊기면 폰이 지켜 두었다가 이어질 때 저장합니다. 버튼 편집을 뒤로 가기로 닫으면 저장할지 묻습니다.
- 폰에서 덱을 고치다 '페이지 추가' 를 누르면 앱이 꺼지던 것을 고쳤습니다.
- **PC 의 덱 편집**: 저장하지 않고 TapDeck 을 끄거나 업데이트하면 먼저 묻고, Windows 를 끌 때는 저장하고, 강제로 꺼졌으면 다음에 이어서 고칩니다. 버튼이 많은 덱을 굴려서 볼 수 있고, 배율 150 % 에서 글자가 잘리지 않습니다.
- **설정 · 덱 파일이 깨져도** 따로 둔 사본으로 켜집니다. 페어링과 덱이 처음 상태로 돌아가던 것을 고쳤습니다.
- **키가 눌린 채 남지 않습니다**: 리모컨이나 모니터 화면을 쓰다 연결이 끊기면 PC 가 누르고 있던 키와 마우스 단추를 뗍니다. 중간에 실패한 매크로도 같습니다.
- **버튼이 적힌 대로 동작합니다**: 모르는 키가 든 단축키는 일부만 누르지 않고 알려 줍니다. 숫자판 키(num0~num9)를 쓸 수 있습니다. 매크로의 10초 넘는 기다리기가 그대로 지켜지고, 2초 넘게 기다리는 매크로는 다시 누르면 멈춥니다. 답이 늦은 버튼을 두 번 누르던 것, 음소거 '끄기/켜기' 를 폰에서 고치면 '전환' 으로 바뀌던 것을 고쳤습니다.
- **프로그램 실행**: 따옴표가 붙은 경로를 그대로 붙여 넣어도 되고, 그 프로그램의 폴더에서 켭니다. 따옴표로 시작하고 끝나는 명령도 실행됩니다. 주소는 https:// 없이 적어도 됩니다.
- PC 소리를 듣는 중에 출력 장치를 바꿔도 소리가 이어집니다.
- **보안**: 연결 해제한 기기는 쓰는 중이어도 바로 끊깁니다. PIN 을 여러 번 틀리면 막는 시간이 점점 길어집니다. PC 에서 연 웹 페이지는 TapDeck 에 말을 걸 수 없습니다. 잠금 화면에서 쓰기를 켜면 로그인 전에는 키 · 소리 · 전원 버튼만 됩니다. 매크로 녹화는 PC 에도 알리고 5분 뒤 스스로 멈춥니다. SQLite 를 새 버전으로 바꿨습니다.
- 프로그램 실행 화면처럼 영어로 바뀌지 않던 글 약 100곳을 옮겼습니다.

---
- **Files over 16 MB now reach the PC** (phone › Files). They used to fail and leave half a file behind.
- **Editing the deck on the PC and the phone at the same time keeps both.** The side that saved last used to erase the other. If both change the same button, the later save stays. (Needs 1.9.2 on both.)
- **Deck changes on the phone are not lost.** If the PC goes away while you edit, the phone keeps them and saves when it is back. Leaving the button editor with Back asks whether to save.
- Fixed: pressing 'Add page' while editing the deck on the phone closed the app.
- **Deck editor on the PC**: closing or updating TapDeck with unsaved changes asks first, shutting down Windows saves them, and after a forced close you can continue. Decks with many buttons can be scrolled, and texts are no longer cut at 150 % scaling.
- **A damaged settings or deck file** no longer resets your pairing and deck: a spare copy is used.
- **No keys stay pressed**: if the connection breaks while you use Remote or Monitor, the PC lets go of held keys and mouse buttons. The same goes for macros that fail halfway.
- **Buttons do what they say**: a shortcut with an unknown key tells you instead of pressing only part of it, and number pad keys (num0 to num9) work. Waits over 10 seconds in macros are kept, and a macro that waits more than 2 seconds stops when pressed again. Fixed: a button with a late answer was pressed twice, and editing 'mute' or 'unmute' on the phone turned it into 'toggle'.
- **Starting programs**: paths pasted with quotes work, and programs start in their own folder. Commands that begin and end with quotes run. Addresses work without https://.
- PC sound on the phone goes on when you switch the output device.
- **Security**: a disconnected device is cut off at once, even in use. Wrong PINs block pairing for longer each time. Web pages opened on the PC cannot talk to TapDeck. With lock-screen control on, only key, sound and power buttons work before you sign in. Macro recording is shown on the PC and stops by itself after 5 minutes. SQLite was updated.
- About 100 texts that stayed Korean in English, such as the program picker, are translated.

## 1.9.1 (2026-12-25) — 업데이트 고침 · Update fix
- 앱 안에서 업데이트하면 지금 쓰는 TapDeck 이 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다 (PC).

---
- Updating from inside the app now replaces the TapDeck you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old (PC).

## 1.9.0 (2026-12-25) — 진짜 상태가 보이는 덱 · A deck that shows what is really on
- **버튼이 실제 상태를 보여 줍니다**: 마이크 · PC 소리 · 앱 소리 · 앱이 켜져 있는지 · Rewynd 와 OBS 녹화/방송 · 스마트 조명 같은 웹 주소의 답 · PC 의 파일을 보고 모양이 바뀝니다. PC 에서 직접 마이크를 꺼도 버튼이 따라가고, 켜기/끄기 버튼은 늘 맞는 쪽을 실행합니다. 하는 중이면 고리가 돌고 문제가 있으면 빨간 표시가 붙습니다.
- **덱 서랍**: 모니터 · 리모컨 · 믹서 같은 다른 화면의 가장자리에서 덱을 꺼내 쓰고 접어 넣습니다. 손잡이를 꾹 눌러 끌면 자리가 바뀌고, 설정 › 메뉴에서 끌 수 있습니다.
- **되돌리기 · 다시 하기 · 비교**: 덱을 고칠 때마다 바로 앞 모습이 남습니다. 예전 때나 다른 프리셋과 다른 점을 보고 하나만, 또는 모두 되돌립니다. 폰과 PC 의 덱 편집에 모두 있습니다.
- **흐름**: 매크로에 '될 때까지 기다리기 · 조건 · 반복' 을 넣을 수 있고, JSON 대신 단계 목록으로 고칩니다. 한 단계씩 눌러 보며 시험하고, 도는 동안 버튼을 다시 누르면 멈춥니다. 예전 매크로는 그대로 열립니다.
- **화면 조각**: PC 창의 한 부분(빌드 상태, 채팅, 미터)을 버튼에 그대로 보여 주고, 누르면 그 자리를 클릭합니다. 창이 다른 창에 가려 있어도 보입니다. 최소화한 창은 보이지 않습니다.
- **상황 덱**: 앞 창 · 시간 · 요일 · 기기에 맞는 페이지로 바뀌고, 왜 바뀌었는지 덱 위에 나옵니다. 자물쇠를 누르면 그 페이지에 머뭅니다.
- **실험실** (폰 앱, 기본 꺼짐): 슬라이더 · 다이얼을 누른 채 기울여 조절하기, 버튼 하나를 누르는 길이나 세기로 셋으로 나누기.
- 명령 실행에 '끝날 때까지 기다리기' 가 생겼습니다. 폰에서도 앱 볼륨 · 마이크 · OBS 동작을 고를 수 있고, 화면 나누기처럼 좁은 창에서도 버튼 편집을 쓸 수 있습니다.
- 폰에서 버튼을 고칠 때 PC 에서만 고칠 수 있는 동작(소리 · 출력 장치 등)의 내용이 지워지던 것을 고쳤습니다.
- PC 와 폰 가운데 한쪽만 1.9 여도 예전 기능은 그대로 됩니다. 새 기능은 양쪽 모두 1.9 일 때 쓸 수 있습니다.

---
- **Buttons show the real state**: microphone, PC sound, app sound, whether an app is running, Rewynd and OBS recording or streaming, the answer of a web address such as a smart light, or a file on the PC. The button follows even when you mute the microphone on the PC itself, and an on/off button always does the right one of the two. A ring turns while busy and a red mark shows a problem.
- **Deck drawer**: pull the deck out from the edge of other screens such as Monitor, Remote and Mixer, then fold it away. Hold the handle and drag to move it, or turn it off in Settings › Menu.
- **Undo, redo and compare**: how the deck looked before each edit is kept. See what differs from an earlier moment or another preset, and take back one thing or everything. Both the phone and the PC deck editor have it.
- **Flows**: macros can now wait until something happens, check a condition and repeat, and you edit them as a list of steps instead of JSON. Test them one step at a time, and press the button again to stop a running flow. Old macros open as before.
- **Window pieces**: show a live part of a PC window (build status, chat, a meter) on a button; a tap clicks that spot. It works while other windows cover it, but not while it is minimized.
- **Situation deck**: the page follows the window in front, the time, the day and the device, and the deck says why it changed. Tap the lock to stay on a page.
- **Labs** (phone app, off by default): hold a slider or dial and tilt to adjust it, and split one button into three by how long or how hard you press.
- Commands can wait until they end. The phone can now pick app volume, microphone and OBS actions, and the button editor now fits narrow windows such as split screen.
- Fixed: editing a button on the phone erased the details of actions that can only be edited on the PC, such as sounds and output devices.
- If only the PC or only the phone has 1.9, everything from before still works. The new features need 1.9 on both.

## 1.8.0 (2026-12-25) — 새 이름 TapDeck · New name: TapDeck
- **이름이 TapDeck 으로 바뀌었습니다** (옛 이름 DeckNow). 설정과 기록은 그대로 이어집니다. 페어링, 덱 버튼, 사운드, 받은 파일 폴더, 자동 시작, 잠금 화면부터 켜기도 그대로입니다. PC 와 폰 가운데 한쪽만 업데이트해도 연결됩니다.
- **새 아이콘 · 시작 화면 · 색**: 아이콘과 시작 애니메이션을 새로 그리고, 심플 테마의 강조 색을 맞췄습니다 (Windows · Android · Wear OS). 다른 테마를 쓰고 있었다면 그 테마는 그대로입니다.
- **이름이 바뀐 다른 앱도 그대로 조작합니다**: Rewynd(옛 ReNow), DropIn(옛 DNCNow) 등 새 이름의 앱과 아직 옛 이름인 앱을 모두 찾습니다. 만들어 둔 덱 버튼은 고칠 필요가 없습니다.
- 가상 마이크의 이름도 TapDeck 으로 바꿉니다. 같은 장치라서 Discord 나 OBS 에서 다시 고르지 않아도 됩니다.
- **업데이트한 뒤 다시 켜기**: 업데이트가 끝나면 앱을 다시 열지 고를 수 있습니다. Android 는 다시 여는 것이 막혀 있으면 알림으로 알려 줍니다.
- **명령줄**: `TapDeck.exe status` 로 상태를, `TapDeck.exe profile list` 로 덱 프리셋을 봅니다. `--json` 을 붙이면 다른 프로그램이 읽기 좋은 한 줄로 답합니다.
- 지금 쓰는 포트를 이 PC 의 다른 NAMU.LABS 앱에게 알려 줍니다.
- Windows 방화벽이 새 이름의 앱을 처음 보고 허용할지 한 번 물을 수 있습니다. 폰이 PC 를 찾지 못하면 연결 페이지의 [Windows 방화벽에서 허용] 을 눌러 주세요.

---
- **DeckNow is now called TapDeck.** Settings and history carry over: pairing, deck buttons, sounds, the received-files folder, start-up and starting at the lock screen. It still connects if only the PC or only the phone is updated.
- **New icon, start animation and colours** for the Simple themes on Windows, Android and Wear OS. If you picked another theme, it stays.
- **Our other renamed apps keep working**: TapDeck finds apps under their new names, such as Rewynd (ReNow) and DropIn (DNCNow), and ones that still have the old name. Your deck buttons need no change.
- The virtual microphone is renamed to TapDeck too. It is the same device, so there is no need to pick it again in Discord or OBS.
- **Reopen after updating**: choose whether the app opens again when an update is finished. Android shows a notification when reopening is blocked.
- **Command line**: `TapDeck.exe status` shows the state and `TapDeck.exe profile list` the deck profiles; add `--json` for a one-line answer that other programs can read.
- It tells other NAMU.LABS apps on this PC which port it uses.
- Windows Firewall may ask once whether to allow the app under its new name. If your phone cannot find the PC, press [Allow in Windows Firewall] on the connection page.

## 1.7.0 (2026-12-23) — 모든 Now 앱 연동
- **새로 들어온 앱**: DNCNow · EditNow · StackNow · PinbNow · RhythmNow · ShootNow · HarborNow
- **DNCNow**: PC 에서 복사해 둔 링크를 버튼 하나로 영상이나 음원으로 받습니다. 링크를 직접 적어 받기 · 파일 변환 · 링크 정보 · 받기 도구 업데이트도 됩니다
- **EditNow**: 영상 열기 · 잘라서 새 파일로 · 두 영상 잇기 · 말소리를 자막 파일로 · 영상 정보. 결과는 원본 옆에 새 파일로 생기고 원본은 그대로입니다
- **게임**: 이미 켜져 있으면 '열기' 가 새로 켜지 않고 그 창을 앞으로 가져옵니다. 게임 소리만 끄고 켤 수 있습니다 (RhythmNow 제외)
- **모든 Now 앱에 창 동작**: 창 앞으로 · 최소화 · 닫기. 닫기는 X 를 누른 것과 같아서 저장할지 묻는 앱은 그대로 묻습니다. 'Now 앱' 화면에서는 켜져 있는 앱에만 나옵니다
- **앱이 스스로 동작을 알려 줄 수 있음**: Now 앱 폴더에 decknow.json 이 있으면 그 동작이 목록 · 덱 편집기에 나옵니다. DeckNow 를 업데이트하지 않아도 됩니다
- **폰의 Now 앱**: '이 기기의 Now 앱' 에 StackNow · ServerNow · ClientNow 추가
- **샤오미 밴드 연결을 폰 앱에 다시 넣음**: 1.0.7 부터 폰 앱에서 빠져 있어 밴드의 DeckNow 가 폰을 거쳐 PC 에 닿지 못하던 문제
- 설치한 앱이 '설치 안 됨' 으로 나오던 것 고침: 지워진 폴더를 가리키는 옛 설치 기록이 남아 있으면 그쪽만 보던 문제

---
- **New apps**: DNCNow, EditNow, StackNow, PinbNow, RhythmNow, ShootNow and HarborNow
- **DNCNow**: one button downloads the link you copied on the PC as video or audio. You can also type a link, convert files, read link details and update the download tools
- **EditNow**: open a video, cut to a new file, join two videos, turn speech into a subtitle file, and read video details. Results are saved as new files next to the original, which is left alone
- **Games**: if a game is already running, 'Open' brings its window to the front instead of starting it again. You can mute just the game (except RhythmNow)
- **Window actions for every Now app**: bring to front, minimize and close. Close works like clicking X, so apps that ask to save still ask. On the 'Now apps' screen they show only for running apps
- **Apps can describe their own actions**: a decknow.json in a Now app's folder adds its actions to the list and the deck editor, with no DeckNow update needed
- **Now apps on your phone**: StackNow, ServerNow and ClientNow added to 'Now apps on this device'
- **Xiaomi band connection is back in the phone app**: it had been missing since 1.0.7, so DeckNow on the band could not reach the PC through the phone
- Fixed installed apps showing as not installed when an old install record pointed to a deleted folder

## 1.6.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 덱 키가 하나씩 솟고 불 켜진 키를 누릅니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 일반 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다
- **Android 앱**에도 같은 애니메이션과 끄기 스위치 (설정). 화면을 누르면 건너뜁니다

---
- **A short startup animation**: the deck keys pop up one by one and the lit key is pressed, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in General. Click or press a key to skip it once. It does not play when animation effects are off in Windows
- **The Android app** has the same animation and switch (in Settings). Tap the screen to skip it

## 1.5.0 (2026-12-22) — Now 앱 연동
- **모든 Now 앱을 DeckNow 에서**: PC 에 설치된 Now 앱을 자동으로 찾아 열고 바로 조작합니다. ReNow · AlarmNow · PlayNow · ControlNow · ShareNow · RemoteNow · MemNow · GOptiNow · StoraNow · NetNow · MapNow · ZipNow · QSetNow · ServerNow · ClientNow · NoVRC · ClaNotiNow · LauncherNow
- **폰/태블릿 'Now 앱' 탭**: 10분 뒤 알람, 메모리 정리, 콘솔 홈, 폴더 백업, 파일 보내기 같은 동작을 누르고 결과를 폰에서 봅니다. 이 기기에 깔린 Now 앱도 여기서 엽니다
- **덱 버튼 동작 'Now 앱'**: PC · 폰 덱 편집기에서 앱과 동작을 고릅니다. 매크로에도 넣을 수 있습니다
- **'덱에 넣기'**: 설치된 앱 버튼을 한 번에 'Now 앱' 페이지로 만듭니다. 이미 있는 버튼은 그대로 둡니다
- 앞으로 나올 Now 앱도 PC 에 설치하면 목록에 나오고 바로 열 수 있습니다
- 정해 둔 동작만 실행하므로 '명령 실행 허용' 을 켤 필요가 없습니다. PC 창 › 기능 · 권한 › 'Now 앱 조작' 에서 끌 수 있습니다
- 메모리 정리 · 방화벽 규칙은 관리자 권한이 필요해, DeckNow 가 일반 권한이면 PC 에 확인 창이 뜹니다

---
- **Every Now app from DeckNow**: finds the Now apps installed on your PC, then opens and controls them. ReNow, AlarmNow, PlayNow, ControlNow, ShareNow, RemoteNow, MemNow, GOptiNow, StoraNow, NetNow, MapNow, ZipNow, QSetNow, ServerNow, ClientNow, NoVRC, ClaNotiNow and LauncherNow
- **'Now apps' tab on the phone/tablet**: set an alarm in 10 minutes, clean memory, open the console home, back up a folder or send a file, and read the result on the phone. Now apps on the device itself open here too
- **Deck action 'Now apps'**: pick an app and an action in the PC or phone deck editor. Works in macros too
- **'Add to deck'** builds a 'Now apps' page for the installed apps in one tap and leaves existing buttons alone
- Future Now apps appear in the list and can be opened as soon as they are installed
- Only preset actions run, so 'Allow commands' can stay off. Turn it off under Features & permissions › 'Control Now apps'
- Memory cleanup and firewall rules need administrator rights; if DeckNow runs without them, the PC asks for confirmation

## 1.4.0 (2026-12-22) — 앱 안에서 업데이트 · ReNow 는 따로 · 깜빡임 고침
- **업데이트를 DeckNow 안에서 끝냅니다**: 새 업데이트 창에서 달라진 점을 보고 '지금 업데이트' 를 누르면 받기 · 설치 · 다시 열기까지 합니다. 브라우저를 열지 않습니다
- **ReNow 를 같이 설치하지 않습니다**: 설치 프로그램 · 포터블 · 초기 설정 · 폰 앱에서 ReNow 설치 항목을 뺐습니다. 이미 설치한 ReNow 는 그대로 남고, 클립 · 리플레이 버튼 연동도 그대로입니다
- **FFmpeg 받기**: 화면 스트리밍에 필요한 FFmpeg 를 ReNow 없이 DeckNow 에서 바로 받습니다 (연동 · 파일, 초기 설정)
- 업데이트해도 바탕 화면 바로 가기 · 자동 실행 설정이 그대로 남습니다
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- 테마 · 언어 · 배율을 바꿀 때 창 전체가 조각조각 다시 그려지던 것 고침
- **알림 영역 아이콘이 없어졌다 생기지 않음**: 탐색기가 다시 시작되거나 화면 배율이 바뀌어도 아이콘을 다시 넣고 (관리자 권한으로 켠 경우 포함), 끝낼 때 남는 유령 아이콘을 지웁니다

---
- **Updates finish inside DeckNow**: the new update window shows what changed, then downloads, installs and reopens the app. No browser
- **ReNow is no longer installed together**: the option is gone from the installer, the portable zip, the setup wizard and the phone app. A ReNow you already installed stays, and clips and replay buttons still work with it
- **Get FFmpeg**: DeckNow downloads the FFmpeg it needs for screen streaming by itself (Integrations · Files, setup wizard)
- Updating keeps your desktop shortcut and start-with-Windows setting
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- Changing theme, language or scale no longer redraws the window piece by piece
- **The notification area icon stays**: it is put back when Explorer restarts or the scale changes (also when running as administrator), and no ghost icon is left after exit

## 1.3.0 (2026-12-18)

### 인터넷에서 연결 — UPnP 로 공유기 포트 자동 열기 (PC · 기본 꺼짐)
- **설정 › 기능 · 권한 › 🌐 인터넷에서 연결 (UPnP)**: 켜면 공유기(UPnP IGD)에 DeckNow 포트 **TCP 48101**(설정한 포트)을 이 PC 로 엽니다. 화면 · 입력 · 덱 · 파일이 모두 이 포트 하나라 이것만 엽니다 (검색용 UDP 48100 은 같은 네트워크용이라 열지 않음).
- 켤 때 경고 창: 포트가 인터넷에 공개되고 연결은 암호화되지 않음(HTTP) · 페어링(PIN)은 그대로 필요 · 믿을 수 있는 내 네트워크에서만 · 더 안전한 VPN 안내.
- 상태 표시: 찾은 공유기 · 바깥 주소 (사설 주소면 이중 공유기 · 통신사 공유 IP 경고) · 열린 포트 · 마지막 확인 시각 · 오류. '공유기 확인' 버튼은 꺼져 있을 때 읽기만 합니다.
- 매핑은 설명 'DeckNow', 기한 1시간 · 20분마다 다시 열기 (없어졌으면 다시 추가, IP 가 바뀌면 다시 맞춤). 기한 있는 매핑을 받지 않는 공유기는 기한 없이 엽니다.
- 끄거나 · DeckNow 를 끝내거나 · 제거할 때 (`DeckNow.exe --upnp-remove`) 지웁니다. 강제 종료돼도 1시간 뒤 공유기가 닫고 다음 시작 때 지웁니다. DeckNow 가 이 PC 로 연 매핑만 지우고, 다른 기기 · 프로그램의 매핑은 덮거나 지우지 않습니다.
- 켜 둔 동안 **인터넷(공인 주소)에서 오는 페어링은 거절**합니다 — PIN 을 인터넷에서 계속 맞혀 보지 못하게. 같은 Wi-Fi 에서 페어링하면 PC 가 바깥 주소를 알려 주고, 폰/태블릿이 집 밖에서 그 주소로 자동 전환합니다.

### 처음 설정 새로 구성 (PC · 폰/태블릿)
- PC: 환영 · 언어 · 테마 (Windows 밝은/어두운 모드 따라가기 추가) → 방화벽 → ReNow → Windows 시작 시 → DeckNow 마이크 → **주요 옵션** (연결 알림 · 원격 전원 · 명령 실행 · 가상 모니터 · 업데이트 확인) → **원격 · 네트워크** (UPnP · 포트 · 페어링 · VPN) → 폰/태블릿 연결 → **실험실** (시스템 튜닝은 원래 경고 창 그대로) → 요약 · 시작하기.
- 폰/태블릿: 언어 → 테마 → 메뉴 → **화면** (화면 켜짐 · 밝기 · 번인 방지) → PC 연결 → **집 밖에서 연결** (PC 의 UPnP · VPN · 저장된 주소) → **실험실** → 요약.
- 모든 단계 건너뛰기 가능, 고르지 않으면 기본값 그대로. 중간에 닫아도 다시 뜨지 않고 (업데이트 뒤에도), PC 는 '처음이신가요?' · 일반 › 초기 설정 다시 열기, 폰은 설정 › 초기 설정 다시 하기로 언제든 다시 엽니다.

### 그 밖에
- 폰/태블릿: PC 에 연결을 확인할 때 PC 가 알려 주는 새 주소(UPnP 바깥 주소 등)를 저장합니다.
- 폰 · Wear OS · 샤오미 시계/밴드 앱 버전을 1.3.0 으로 맞췄습니다. ReNow 1.3.1 동봉.

---

### Connect from the internet — open the router port automatically with UPnP (PC · off by default)
- **Settings › Features · permissions › 🌐 Connect from the internet (UPnP)**: when on, maps the DeckNow port **TCP 48101** (your configured port) on the router (UPnP IGD) to this PC. Screen, input, deck and files all use this one port, so only it is opened (discovery UDP 48100 is for the same network and is not opened).
- A warning appears before it turns on: the port is exposed to the internet and the connection is not encrypted (HTTP) · pairing (PIN) is still required · only on a network you trust · a VPN is the safer option.
- Status: router found · external address (warns about double NAT / carrier-shared IPs) · open ports · last check time · errors. 'Check router' only reads while it is off.
- Mappings use the description 'DeckNow' with a 1-hour lease, renewed every 20 minutes (re-added if missing, updated when the PC's IP changes). Routers that refuse leased mappings get a permanent one.
- Removed when turned off, when DeckNow quits, and on uninstall (`DeckNow.exe --upnp-remove`). If DeckNow is killed, the router closes it after 1 hour and it is removed on the next start. Only mappings DeckNow made for this PC are removed; mappings of other devices or programs are never overwritten or removed.
- While it is on, **pairing requests from the internet (public addresses) are refused** so the PIN can't be guessed from the internet. Pair on the same Wi-Fi; the PC then reports its external address and the phone/tablet switches to it automatically when away.

### First-run setup rebuilt (PC · phone/tablet)
- PC: welcome · language · theme (now with follow Windows light/dark) → firewall → ReNow → start with Windows → DeckNow mic → **main options** (connection alerts · remote power · run command · virtual display · update check) → **remote · network** (UPnP · port · pairing · VPN) → connect phone/tablet → **labs** (system tweaks keep their original warning) → summary · Get started.
- Phone/tablet: language → theme → menu → **screen** (screen on · brightness · burn-in protection) → connect PC → **connect away from home** (UPnP on the PC · VPN · saved addresses) → **labs** → summary.
- Every step can be skipped; anything not chosen stays at its default. Closing it midway counts as seen (it won't come back, also after updates); reopen it anytime with 'New here?' / General › Open setup again on the PC or Settings › Run initial setup again on the phone.

### Other
- Phone/tablet: saves new addresses the PC reports (such as the UPnP external address) when checking the connection.
- Phone, Wear OS and Xiaomi watch/band apps are now 1.3.0. Bundles ReNow 1.3.1.

## 1.2.1 (2026-12-18)
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다.

---

- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often.

## 1.2.0 (2026-12-18)

### 실험실 2차 — 시스템을 건드리는 실험 기능 (기본 꺼짐, ⚙ 표시)
켤 때 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 주는 경고 창이 뜨고, '이해했고 켭니다' 를 눌러야 켜집니다. 끄면 바꾸기 전 값으로 정확히 되돌립니다 (그사이 직접 바꾼 값은 건드리지 않음).
- 🧪 ⚙ **덱을 쓰는 동안 PC 잠들지 않게** (PC): 폰 · 태블릿이 화면을 보거나 버튼을 누르는 동안(마지막 사용 뒤 2분까지) Windows 절전을 막습니다. '화면도 켜 두기' 선택. Windows 전원 요청이라 끄거나 DeckNow 를 끝내면 바로 사라집니다.
- 🧪 ⚙ **Wi-Fi 어댑터 절전 끄기** (PC): DeckNow 가 켜져 있는 동안 지금 전원 계획의 '무선 어댑터 설정 › 절전 모드' (전원 연결 · 배터리)를 최대 성능으로. 원래 값은 설정 폴더의 `labs-restore.json` 에 적어 두고, 끄거나 · 끝내거나 · 강제 종료 뒤 다음 시작 때 · 제거할 때 되돌립니다.
- 🧪 ⚙ **화면을 보는 동안 Wi-Fi 스트리밍 모드** (PC): 화면을 보거나 조작하는 동안 Wi-Fi 백그라운드 검색을 멈추고 스트리밍 모드로 (몇 초마다 끊기듯 멈추는 현상 줄이기). 저장되는 설정 없음.
- 🧪 ⚙ **Wi-Fi 지연 줄이기** (폰 · 태블릿): DeckNow 화면이 앞에 있는 동안 Wi-Fi 저지연 잠금.
- 🧪 ⚙ **충전 중에는 화면 안 꺼짐** (폰 · 태블릿): `stay_on_while_plugged_in` 을 충전기 · USB · 무선 충전(7)으로. 권한(WRITE_SECURE_SETTINGS)은 앱이 알려 주는 adb 명령으로 한 번 줍니다.
- 🧪 ⚙ **배터리 최적화에서 빼기** (폰 · 태블릿): Android 가 DeckNow 를 뒤에서 멈추지 않게. 끄면 원래 상태로 바꿀 설정 화면을 열어 줍니다.
- **실험실 › 모두 되돌리기** (PC · 폰): 실험 기능을 모두 끄고 바꾼 시스템 값을 원래대로. PC 제거 프로그램도 파일을 지우기 전에 되돌립니다.

### 그 밖에
- 폰 · Wear OS · 샤오미 시계/밴드 앱 버전을 1.2.0 으로 맞췄습니다. ReNow 1.2.0 동봉.

---

### Labs round 2 — experiments that change system settings (off by default, marked ⚙)
Turning one on shows a warning with what changes, possible problems and how to undo it, and needs 'I understand, turn it on'. Turning it off restores the exact previous values (values you changed yourself meanwhile are left alone).
- 🧪 ⚙ **Keep the PC awake while the deck is in use** (PC): blocks Windows sleep while the phone/tablet views the screen or presses buttons (up to 2 minutes after the last use), optionally keeping the screen on too. It is a Windows power request, gone as soon as you turn it off or quit DeckNow.
- 🧪 ⚙ **Turn off Wi-Fi adapter power saving** (PC): while DeckNow runs, sets the current power plan's 'Wireless Adapter Settings › Power Saving Mode' (plugged in and battery) to Maximum Performance. The original values are saved in `labs-restore.json` in the settings folder and restored when turned off, on quit, on the next start after a crash, or on uninstall.
- 🧪 ⚙ **Wi-Fi streaming mode while viewing the screen** (PC): stops Wi-Fi background scans and uses streaming mode while the screen is viewed or controlled (less stutter every few seconds). Nothing is saved.
- 🧪 ⚙ **Lower Wi-Fi latency** (phone/tablet): low-latency Wi-Fi lock while DeckNow is on screen.
- 🧪 ⚙ **Screen stays on while charging** (phone/tablet): sets `stay_on_while_plugged_in` to charger · USB · wireless (7). The permission (WRITE_SECURE_SETTINGS) is granted once with the adb command the app shows.
- 🧪 ⚙ **Exclude from battery optimization** (phone/tablet): keeps Android from stopping DeckNow in the background. Turning it off opens the settings screen to set it back.
- **Labs › Revert all** (PC · phone): turns off all experiments and restores changed system values. The PC uninstaller also restores them before removing files.

### Other
- Phone, Wear OS and Xiaomi watch/band apps are now 1.2.0. Bundles ReNow 1.2.0.

## 1.1.0 (2026-12-18)

### 새 기능
- **웹 요청 (웹훅 · HTTP API) 동작**: 버튼으로 Home Assistant · IFTTT · Discord 웹훅 · 스마트 조명 같은 주소에 GET · POST · PUT · PATCH · DELETE 요청을 보냅니다. 보낼 내용 · 내용 형식 · 헤더(`이름: 값`)를 적을 수 있고, 결과 코드와 응답 앞부분을 알려 줍니다 (10초 제한).
- **창 제어 동작**: 앱 창을 앞으로 가져오기(창이 없으면 적어 둔 경로로 실행) · 최소화 · 최대화 ↔ 원래 크기 · 닫기 · 항상 위 켜기/끄기 · 다음 모니터로 옮기기. 앱을 비우면 지금 앞에 있는 창에 합니다.
- **버튼에 실시간 값 표시**: 버튼마다 시계 · 날짜 · CPU/GPU 사용률 · CPU/GPU 온도 · 메모리 · 내려받기/올리기 속도 · PC 볼륨 중 하나를 크게 보여 줍니다 (폰 · 태블릿 덱). 그런 버튼이 화면에 있을 때만 2초마다 PC 값을 읽습니다.
- PC · 폰 덱 편집 모두에서 새 동작과 실시간 값을 고를 수 있습니다.

### 실험실 (기본 꺼짐)
- 실험실 맨 위에 경고 문구를 넣고, 실험 기능 이름 앞에 🧪 를 붙였습니다.
- 🧪 **기기가 멀어지면 PC 잠금** (PC): 폰 · 태블릿의 DeckNow 소식이 정해 둔 시간(30초~10분) 동안 끊기면 PC 를 잠급니다. 켤 때 한 번 더 확인합니다.
- 🧪 **덱 자동 백업** (PC): 하루 한 번 덱과 프리셋을 설정 폴더의 `backups` 에 zip 으로 (최근 7개). '지금 백업' · '백업 폴더 열기'.
- 🧪 **버튼 결과 읽어 주기** (폰 · 태블릿): 덱 버튼 결과를 기기 음성(TTS)으로 읽습니다.
- 🧪 **손을 가까이 대면 깨우기** (폰 · 태블릿): 화면 보호기 중 근접 센서 앞에 손을 대면 보호기를 끕니다.

### 그 밖에
- 폰 · Wear OS · 샤오미 시계/밴드 앱 버전을 1.1.0 으로 맞췄습니다. ReNow 1.1.9 동봉.

---

### New
- **Web request (webhook · HTTP API) action**: send GET · POST · PUT · PATCH · DELETE requests to Home Assistant, IFTTT, Discord webhooks, smart lights and so on, with optional body, content type and headers (`Name: value`). Shows the status code and the start of the reply (10 s timeout).
- **Window control action**: bring an app to the front (runs a given path if it has no window) · minimize · maximize ↔ restore · close · always on top · move to the next monitor. With no app it acts on the window in front.
- **Live values on buttons**: show a clock, date, CPU/GPU usage, CPU/GPU temperature, memory, download/upload speed or PC volume in large text on a button (phone/tablet deck). PC values are read every 2 s only while such a button is on screen.
- Both the PC and the phone deck editors can set the new actions and live values.

### Labs (off by default)
- Labs now starts with a warning, and experimental features are marked with 🧪.
- 🧪 **Lock the PC when the device goes away** (PC): locks the PC when the phone/tablet DeckNow goes silent for a set time (30 s – 10 min). Asks once more when turned on.
- 🧪 **Automatic deck backup** (PC): once a day, zips the deck and presets into `backups` in the settings folder (last 7 kept), plus 'Back up now' and 'Open backup folder'.
- 🧪 **Read button results aloud** (phone/tablet): reads deck button results with the device's text-to-speech.
- 🧪 **Wake with a hand wave** (phone/tablet): holding a hand over the proximity sensor turns off the screen saver.

### Other
- Phone, Wear OS and Xiaomi watch/band apps are now 1.1.0. Bundles ReNow 1.1.9.

## 1.0.10 (2026-12-16)

### 새 기능
- **프로그램 실행 · 여러 프로그램 실행: '설치된 프로그램에서 고르기' / '직접 경로 입력' 선택**
  - 설치된 프로그램: 시작 메뉴의 프로그램과 스토어 앱을 검색해서 고릅니다. 여러 프로그램은 Ctrl · Shift 로 여러 개를 골라 한 번에 넣습니다. 폰 · 태블릿의 덱 편집에서도 PC 의 목록을 불러와 고를 수 있습니다.
  - 직접 경로 입력: 찾아보기 버튼과 **문법 예시**(프로그램 이름 · 전체 경로 · 환경 변수 · 배치 파일 · 바로 가기 · 앱 주소 · 스토어 앱 · 인수 · 작업 폴더)를 보여 줍니다.
  - 여러 프로그램 목록에서 `#` 으로 시작하는 줄은 메모로 건너뜁니다. 버튼 설명과 실행 결과에 파일 이름 대신 프로그램 이름을 씁니다.
- 폰 앱의 '프로그램 실행'에 작업 폴더 칸을 추가했습니다.

## 1.0.9 (2026-12-16)

### 새 기능
- **ReNow 녹화 버튼**: 'ReNow 리플레이' 동작에 '녹화 시작/정지' · '녹화 일시정지'를 추가했습니다 (ReNow 1.1.8 의 새 녹화 기능).
- **ReNow 1.1.8 동봉**: 처음부터 끝까지 녹화 · 일시정지 · 정지 (`Ctrl + Alt + F11` / `Ctrl + Alt + F12`).

### 고친 것
- 창을 열거나(트레이에서 열 때 포함) 페이지를 바꿀 때 잠깐 검은 화면 · 반쯤 그린 회색 칸으로 깨져 보이던 문제: 다 그린 뒤 한 번에 보이도록 고쳤습니다.

## 1.0.8 (2026-12-16)

### 새 기능
- **버튼 하나로 여러 프로그램 한꺼번에 실행**: 동작 종류에 '여러 프로그램 한꺼번에 실행'(폰 · 태블릿: '여러 프로그램')을 추가했습니다.
  - 한 줄에 프로그램 하나씩 적고, 인수가 있으면 `경로 | 인수` 처럼 `|` 뒤에 적습니다 (예: `chrome.exe | https://twitch.tv`). `discord:` · `steam://…` 같은 주소도 됩니다.
  - PC 편집 창에는 '프로그램 찾아 추가…' 버튼으로 여러 파일을 한 번에 고를 수 있습니다.
  - 버튼을 누르면 목록의 프로그램을 동시에 실행합니다. 하나가 실패해도 나머지는 그대로 실행되고, 결과에 실패한 것만 따로 알려 줍니다.

## 1.0.6 (2026-12-11)

### 새 기능
- **부팅 직후 잠금 화면에서도 조작**: 일반 › Windows 시작 › '잠금 화면 (부팅 직후)'. 작업 스케줄러에 '컴퓨터를 시작할 때 · SYSTEM' 작업으로 등록되어, Windows 가 켜지면 로그인 전 잠금 화면부터 폰/태블릿의 덱 · 키 입력이 됩니다 (내 설정 · 페어링 그대로). 로그인하면 내 DeckNow 가 이어받습니다.
  - SYSTEM 으로 실행되는 exe 는 관리자만 바꿀 수 있는 `ProgramData\DeckNow\boot` 에 복사해 둠 (앱을 업데이트하면 관리자 권한 DeckNow 가 켜질 때 같이 바뀜).
  - 등록 · 해제 때 관리자 확인(UAC) 한 번.

## 1.0.5 (2026-12-11)

### 고친 것
- **버그**: Discord 라이브 · OBS 에서 내 목소리가 울려(두 번) 들림.
  - **원인**: 마이크 모드의 '내 목소리도 듣기'가 목소리를 Windows 기본 재생 장치로도 보냈음. OBS 데스크톱 오디오와 Discord 화면 공유는 그 장치를 녹음하므로, 마이크로 한 번 + 스피커로 한 번 = 두 번 들어감.
  - **수정**: '내 목소리도 듣기'는 직접 고른 '같이 듣기' 장치로만 보내고, Windows 기본 재생 장치로는 보내지 않음 (사운드보드는 그대로).
  - **같이 확인**: Windows 소리 설정의 '이 장치로 듣기'가 켜진 마이크도 같은 울림을 만듦 → 음성 화면에 '목소리 울림 원인 발견' 카드와 녹음 장치 설정 열기 버튼을 띄움.
- **버그**: '로그인하면 자동 실행'을 다른 프로그램(LauncherNow 등)이 `--tray` 없이 등록했으면 창이 뜨던 것 — DeckNow 가 켜질 때 시작 항목의 인수를 바로잡음.
- **Android**: 폰/태블릿 앱을 가로 화면 전용으로 (세로로 돌리면 화면이 깨지던 문제). 설정의 '화면 방향 (폰)' 항목을 없앰.

### 새 기능
- **홈**: 버그 리포트(개인정보를 가린 로그 ZIP + 요약이 채워진 메일) · 이메일 · X · 후원 버튼.

## 1.0.4 (2026-12-09)

### 고친 것
- **버그**: Windows 시작 방식을 '관리자 권한으로 실행 · 서비스처럼 (UAC 창 없음)' 으로 등록했는데도 관리자로 실행된 프로그램(작업 관리자 · 일부 게임 · MemNow 같은 도구)이 앞에 있으면 폰/태블릿의 터치 · 키 입력이 먹히지 않음.
  - **조건**: 로그온할 때 말고 다른 경로로 DeckNow 가 켜지면 (앱 안 업데이트 뒤 다시 시작 · 설정의 다시 시작 · 직접 실행) 등록된 작업을 거치지 않고 일반 권한으로 켜졌음. Windows 는 일반 권한 프로그램이 관리자 창에 입력을 넣는 것을 막음.
  - **수정**: 'UAC 창 없음' 방식이면 일반 권한으로 켜졌을 때 등록된 작업으로 관리자 권한 DeckNow 를 띄우고 넘겨 줌 (작업이 이 DeckNow 를 가리킬 때만 · 관리자 쪽이 실제로 켜진 것을 확인한 뒤에만 넘김, 아니면 일반 권한으로 계속). 작업은 일반 권한에서도 실행할 수 있게 등록하고, 예전에 등록한 작업도 다음 로그온 때 저절로 새로 등록됨.

### 새 기능
- **일반 › 지금 권한**: 지금 관리자 권한인지 일반 권한인지 보여 주고, 일반 권한이면 '관리자 권한으로 다시 시작' 버튼 (작업으로, 안 되면 UAC 확인).

## 1.0.3 (2026-12-09)

### 새 기능
- **PC 창 › 실험실** 페이지: 1.0.2 의 Claude Code 알림(ClaNotiNow) 을 PC 에서도 다룹니다. 후크 설치 · 제거, 지금 상태(후크 · 사용량 수신 · 마지막 사용량), 테스트 알림, 알림 규칙(작업 끝 알림 방식 · 짧은 작업 무시 · 권한/질문 · 사용량 · 5시간/주간 초기화). 폰 · 태블릿 앱의 실험실과 같은 설정을 씁니다.

### 고친 것
- **버그**: PC 의 DeckNow 창에 실험실 탭이 없어 ClaNotiNow 를 PC 에서 켤 수 없음.
  - **조건**: 1.0.2 에서 실험실 기능은 폰 · 태블릿 앱 설정에만 있었음.
  - **수정**: PC 창 왼쪽 메뉴에 '실험실' 페이지 추가 (한국어 · English).

## 1.0.2 (2026-12-09)

### 새 기능
- **실험실 › Claude Code 알림 (ClaNotiNow)** (기본 꺼짐): 이 PC 의 Claude Code 가 일을 마치거나 답 · 승인을 기다릴 때, 사용량이 80 · 90 · 99 · 100% 를 넘거나 5시간 · 주간 한도가 초기화될 때 폰 · 태블릿의 DeckNow 앱에 알림을 띄웁니다. [ClaNotiNow](https://github.com/kgy9948/ClaNotiNow) 의 'DeckNow 플러그인' 방식이 쓰는 쪽입니다: Claude Code 후크 · statusline 이 이 PC 의 DeckNow (127.0.0.1 만) 로 보내고, 앱이 가져가 알림으로 보여 줍니다. 후크 설치 · 제거는 ClaNotiNow 와 같은 규칙(다른 설정은 그대로, 바꾸기 전 백업).
- **샤오미 밴드: Notify for Xiaomi 지원**: Mi Fitness 대신 Notify for Xiaomi 로 밴드를 쓰는 폰에서도 밴드 → 폰 → PC 가 됩니다. 폰 앱이 Mi Fitness 를 먼저 찾고, 없으면 Notify 에 연결합니다. 실제 Band 10 + Galaxy 폰(Notify)에서 확인.
- **밴드 앱**: 기기 언어를 제대로 읽어 한국어 밴드에서는 한국어로 나옵니다. 연결 오류는 짧은 제목(빨강) + 해야 할 일(작은 글씨)로 나눠 보여 주고, 폰 경유 화면에서는 쓸모없는 '이 PC 잊기' 를 숨깁니다. 폰이 PC 에 못 닿을 때(페어링 없음 / PC 꺼짐)도 밴드 언어로 이유를 보여 줍니다.
- 설정 › 워치 · 밴드: 밴드 상태를 사람 말로 (Mi Fitness · Notify 없음, 밴드 미연결, 권한 대기 등), 설치 안내에 Notify 방법 추가.

### 고친 것
- **버그**: 1.0.1 로 앱 안에서 업데이트하면 폰 · 태블릿에 Wear OS 시계 앱이 깔림.
  - **조건**: 릴리스에 `.apk` 가 둘(`DeckNow-1.0.1.apk`, `DeckNow-Wear-1.0.1.apk`)이고, 업데이트 확인이 마지막 `.apk` 를 고름 (패키지 이름이 같아 그대로 덮어써짐).
  - **수정**: v1.0.1 릴리스의 시계 앱을 `DeckNow-Wear-1.0.1.zip` 으로 바꿔 올렸고(이미 나간 1.0.0 앱도 이제 올바른 APK 를 받음), 업데이트 확인은 `DeckNow-<버전>.apk` 만 고르고 시계용은 건너뜁니다. 시계 앱은 계속 zip 으로 냅니다. 잘못 깔린 기기는 `DeckNow-1.0.1.apk` 를 다시 설치하면 설정 · 페어링이 그대로 돌아옵니다.
- **버그**: 밴드에 "Could not reach the phone" 이 뜨고 아무것도 안 됨.
  - **조건**: 폰에 Mi Fitness 가 없고 밴드를 Notify for Xiaomi 로 연결해 쓸 때 (밴드 다리가 Mi Fitness 에만 붙었음).
  - **수정**: 위의 Notify 지원.

## 1.0.1 (2026-12-09)

### 새 기능
- **연결 알림**: 폰 · 태블릿 앱에서 이 PC 를 골라 PIN 입력 창을 열면 PC 에 "📱 ○○ 이(가) 연결하려고 합니다" 알림이 PIN 과 함께 뜹니다 (누르면 DeckNow 창). PIN 이 틀리면 · 연결되면 알림. 홈 › 폰/태블릿 연결 에서 끌 수 있고, '페어링한 기기가 10분 넘게 없다가 다시 연결되면 알림' 도 고를 수 있습니다 (기본 꺼짐).
  - 앱 쪽 알림 요청은 이번 버전의 폰 · 태블릿 앱부터. 예전 앱은 PIN 을 넣었을 때(틀림 · 연결됨) 알림만 뜹니다.
- **폰 지원**: 태블릿이 아닌 폰에서도 쓰기 좋게 바꿨습니다.
  - 폰은 세로로도 씁니다. 설정 › **화면 방향 (폰)** 에서 돌리는 대로(기본) · 세로 고정 · 가로 고정. 태블릿은 예전처럼 가로.
  - 좁은 화면: 리모컨은 터치패드 위 · 키보드 아래로 쌓고, 파일은 보내기 · 받기 · 클립보드를 위쪽 탭으로 하나씩, 화면 제목의 버튼 줄은 제목 아래로 내려 옆으로 밀어 봅니다.
  - 낮은 화면(폰 가로): 믹서 채널을 한 줄 머리 · 한 줄 값으로 줄여 페이더를 길게, 옆 메뉴 칸도 조금 낮게.
  - 앱 · PC 창의 '태블릿' 표현을 '이 기기' (앱) · '폰/태블릿' (PC) 으로. 탐색기 '보내기' 메뉴 이름은 'DeckNow (폰·태블릿으로)' 로 바뀌고 예전 이름은 지웁니다.
- **워치 · 밴드 받기**: Wear OS 시계 APK 와 샤오미 밴드 · 워치(Vela) rpk 를 릴리스에 같이 올립니다 (`DeckNow-Wear-<버전>.zip` · `DeckNow-Band-<버전>.rpk` · `DeckNow-Watch-<버전>.rpk`). 앱 › 설정 › **워치 · 밴드** 에 기기별 설치 · 페어링 방법과 받기 버튼, 사이트 · README 에도 같은 안내.

### 고친 것
- **폰에서 믹서 탭을 열면 앱이 튕기고, 다시 켜도 계속 튕김**
  - 조건: 폰 가로처럼 화면 높이가 낮아 페이더가 손잡이(22dp)보다 짧을 때. 마지막 탭(믹서)을 기억해 다시 켜면 바로 믹서가 열려 또 튕김.
  - 고침: 페이더 손잡이 위치 범위가 뒤집히지 않게 하고, 낮은 화면은 채널을 줄여 페이더 길이를 확보. 앱이 튕기면 다음 실행은 마지막 탭 대신 첫 화면에서 열립니다.

## 1.0.0 (2026-12-09) — 첫 공개 릴리스

> 예전에 1.0.0 ~ 1.0.6 으로 나왔던 내용을 모두 합쳐 **1.0.0 으로 다시 시작**합니다. 예전 번호를 쓰고 있었다면 앱 안의 업데이트 확인이 1.0.0 을 새 버전으로 보지 않으니, 이 릴리스의 설치 파일(태블릿은 APK)로 한 번 덮어 설치하세요. 설정 · 페어링은 그대로 남습니다.

### 기본 기능
- 태블릿 · 폰 앱과 PIN 페어링 (같은 Wi-Fi 자동 검색 · 주소 직접 입력).
- 덱(스트림덱) · 덱 편집기 · 리모컨(마우스 · 키보드) · 게임패드 · 볼륨 믹서 · PC 상태.
- 미니 모니터: 하드웨어 인코더(NVENC · AMF · QSV) 화면 스트리밍, 가상 모니터.
- 파일 주고받기 · 클립보드 · 탐색기 '보내기 → DeckNow'.
- OBS Studio 연동 (WebSocket), ReNow 리플레이 · 클립 연동.
- 테마 12종 (ReNow 와 같음) · 한국어 / English · Windows 시작 시 실행(일반 · 관리자 · UAC 없음).

### PC 창 · 설치 · 업데이트
- **DeckNow 창을 ReNow 와 같은 구성으로**: 왼쪽 메뉴 + 페이지(홈 · 서브 모니터 · 화면 · 가상 모니터 · 성능 프리셋 · 연동 · 파일 · 기능 · 권한 · 일반 · 테마 · 기록) + 아래 상태 막대(연결 상태 · 서브 모니터 · 덱 편집). 창 크기도 ReNow 와 같고, 메뉴 아래에 지금 PIN 을 늘 보여 줍니다.
  - 홈: 머리글 · 태블릿 연결(PIN · LAN/VPN 주소 전부 · VPN 연결 안내) · 페어링된 기기 · 바로 가기.
  - 테마 페이지: ReNow 와 같은 미리보기 격자(누르면 바로 바뀜) + Windows 밝은/어두운 모드 따라가기.
- **심플 테마가 기본 · 맨 앞**: '모던 다크 · 모던 라이트' 를 **심플 다크 · 심플 라이트** 로 이름을 바꾸고 테마 목록 맨 앞에 둡니다. 새로 설치하면 심플 다크 + Windows 밝은/어두운 모드 따라가기(밝으면 심플 라이트)가 기본이고, 초기 설정 · 태블릿 앱 초기 설정도 심플이 먼저 골라져 있습니다. 예전에 고른 '모던 …' 은 자동으로 '심플 …' 로 바뀝니다 (PC · ReNow · 태블릿 앱 모두).
- **글꼴 크기**: 테마 › 글꼴 › 글꼴 크기 에서 DeckNow 창 글자를 80~150% 로 바꿉니다. 버튼 · 입력 칸 · 고르기 단추 · 카드 제목 · 메뉴 높이도 같이 늘어나 글자가 잘리지 않습니다. 고르면 바로 바뀌고 저장됩니다.
- **글꼴 고르기**: 테마 › 글꼴 에서 Windows 에 설치된 글꼴 중 하나를 고르면 DeckNow 창 · 서브 모니터(PC 상태 대시보드 포함) · 덱 편집 · 가상 모니터 창에 바로 적용됩니다. 목록은 이름마다 그 글꼴로 보여 주고 검색 · 미리보기가 있습니다. '기본으로' 를 누르면 테마 기본 글꼴로 돌아갑니다. 고른 글꼴이 지워졌으면 테마 기본 글꼴을 씁니다.
- **한 번에 하나만 실행**: DeckNow 가 이미 실행 중이면(옛 이름 · 다른 폴더 · 관리자 권한으로 실행된 것 포함) '이미 실행 중' 창에서 **열기 · 강제 종료 후 새로 시작 · 닫기** 를 고릅니다. 관리자 권한으로 실행 중인 것은 UAC 로 끕니다. 로그온 자동 시작이 겹치면 창 없이 조용히 끝납니다.
- **초기 설정**: 처음 실행하면 단계별로 언어 · 테마 → 방화벽 허용 → ReNow 설치 → Windows 시작 시 → 태블릿 연결(PIN) 을 안내합니다. 창 위쪽 '처음이신가요?' 와 트레이 메뉴 › 초기 설정… 으로 다시 열 수 있습니다.
- **창 머리글**: 로고 · 버전, 업데이트 로그, GitHub 저장소(등록된 경우), 처음이신가요?, 다시 시작, 강제 종료.
- **Windows 시작 시 창**: 창 열기 · 최소화로 실행(백그라운드 알림 ON / OFF). 창 › 모양 · 도구 와 초기 설정에서 고릅니다.
- **성능 프리셋 7단계** (예전 리소스 제한): 고효율 · 효율 · 균형(권장, 예전 자동) · 성능 · 고성능 · 최고 · 사용자 지정. 태블릿 앱에서도 같은 7단계로 바꿉니다.
  - 화면 상한(해상도 · fps · 비트레이트 · 동시 화면) · PC 상태 갱신 간격 · 대기 시간
  - 시스템 제어: DeckNow 우선순위 · 화면 인코더 CPU / GPU 스케줄링 우선순위 · P/E 코어 · 효율 모드 · 메모리 반납 · 1ms 타이머
  - 전원 관리(태블릿이 쓰는 동안만): 고성능 · 최고의 성능 등. 안 쓰거나 끄면 원래대로, 비정상 종료 뒤에는 다음 실행 때 되돌림
- **배율이 다른 모니터에서 글자가 버튼 밖으로 튀어나감 · 너무 작게 보임**: 주 모니터(예: 100%)와 배율이 다른 모니터(예: 150%)로 창을 옮기거나 그 모니터에서 열면, 글자만 커지고(어떤 글자는 2.25배) 버튼 · 카드 · 창 크기는 그대로라 글자가 칸 밖으로 튀어나갔습니다. 이제 창이 있는 모니터의 배율을 따라 창 크기 · 여백 · 버튼 · 글자 · 아이콘을 함께 다시 그립니다 (보던 페이지 유지). 그 모니터에서 처음 열려도 같습니다.
- **업데이트 확인 (GitHub)**: 늘 GitHub 저장소(kgy9948/DeckNow)의 최신 릴리스와 비교합니다. 창 위쪽 **업데이트 확인** 버튼과 일반 › 업데이트 › **지금 확인** — 새 버전이면 변경 내역과 **받아서 설치**(설치 프로그램을 받아 실행) · GitHub 에서 보기. 시작할 때 하루 한 번 자동으로 확인해 새 버전이 있으면 트레이 알림으로 알려 줍니다 (일반 › 업데이트 › 자동 확인 에서 끔). 태블릿 앱 설정 › 정보 에도 업데이트 확인 · APK 받기가 있습니다.
- 창 머리글 · 정보의 버전이 GitHub 릴리스 · 설치 프로그램 번호와 같습니다 (실행 파일 버전을 그대로 씀).
- **ReNow 와 테마 맞추기**: 테마 › 자동 › ReNow 와 테마 맞추기 를 켜면 ReNow 도 지금 테마(와 Windows 밝은/어두운 모드 따라가기)로 바뀌고, 그다음엔 어느 쪽에서 바꿔도 다른 쪽이 바로 따라 바뀝니다. 꺼져 있던 앱은 다음에 켤 때 맞춥니다.
- **배포 패키지**: DeckNow.exe 하나 + ReNow 설치 파일 + 안드로이드 앱(APK, 릴리스 서명) + 설명서.
- **설치 프로그램 / 포터블 두 가지 배포**: DeckNow-<버전>-Setup.exe (나만 · 모든 사용자 선택, 설치 폴더 고르기, ReNow 같이 설치, 태블릿 APK 저장, 시작 메뉴 · 바탕 화면 바로 가기, Windows 설정 › 앱 목록 등록) · DeckNow-<버전>-Portable.zip (설치 없이 바로 실행).
- **제거 프로그램**: Windows 설정 › 앱 › DeckNow › 제거 → 사용자 데이터 유지하고 제거 · 사용자 데이터 전부 삭제 · 다시 설치 · 취소. Windows 시작 시 실행 · 보내기 메뉴 · 방화벽 규칙도 같이 정리합니다. 문서\DeckNow 의 받은 파일 · 사운드는 지우지 않습니다.
- 설치 프로그램으로 설치한 ReNow(나만 · 모든 사용자)도 찾습니다.
- 제거 프로그램 명령줄 /action=keep|purge|reinstall (고르기 화면 건너뛰기).
- **앱 안의 'ReNow 설치' 도 설치 프로그램으로**: DeckNow 의 ReNow 폴더에 ReNow 설치 프로그램을 같이 넣고, 창 · 초기 설정 · 태블릿에서 설치를 누르면 그것을 조용히 실행합니다 → ReNow 도 Windows 설정 › 앱 목록 · 시작 메뉴 · 제거 프로그램까지 갖춤. 설치 프로그램이 없는 예전 배포본은 예전처럼 폴더 복사.
- 테스트 프로필(--profile)로 실행한 DeckNow 는 ReNow 도 같은 프로필로 설치 · 실행합니다 (사용자 ReNow 와 섞이지 않게).
- 제거 프로그램 '사용자 데이터 전부 삭제' 가 DeckNow 가 설치한 가상 모니터 드라이버(장치 · 드라이버 패키지 · ProgramData\PCLink · 해상도 설정 폴더)도 지웁니다 (관리자 확인). '유지' · '다시 설치' 는 드라이버를 남겨 둡니다.
- 미니 모니터가 ReNow 가 받은 FFmpeg(%LOCALAPPDATA%\ReNow\ffmpeg)도 찾아 씁니다.

### 서브 모니터 (태블릿 없이 보조 모니터로)
- **서브 모니터 모드** (태블릿 없이): PC 의 보조 모니터를 전체 화면으로 써서 7가지 화면을 띄웁니다 — 덱(덱 프리셋 버튼 · 토글 · 폴더 · 슬라이더 · 다이얼 · 길게 누르기), PC 상태, 미디어 · 믹서(지금 재생 중 · 앨범 아트 · 이전/재생/다음 · 전체 · 마이크 · 앱별 볼륨과 소리 막대), 시계(큰 시계 · 날짜), 시계 · 알림(+ 최근 Windows 알림), 시계 · 알림 · 덱(셋을 한 화면에), ReNow(버퍼 상태 · 대상 · 인코더 · 단축키 · 자동 클립 · 리플레이 저장/짧게 저장/일시정지 · 최근 클립).
  - **PC 상태는 태블릿 앱의 PC 상태 대시보드와 같은 모양**이고 테마마다 다릅니다: 올드 · 클래식 = 옛 작업 관리자(초록 LED · 코어별 그래프), 라이트 = Windows 10 작업 관리자 성능 탭, 기본 = Windows 11 새 작업 관리자, 리퀴드 = 활성 상태 보기 + 유리 카드 · 링 게이지, 오픈소스 = GNOME 시스템 감시 '리소스', 심플 = 링 + 그래프 타일 (다크 짝은 색만 다름). 1분 그래프.
  - **화면 구성**: DeckNow 창 › 서브 모니터 › 화면 구성에서 화면마다 보이기/숨기기(체크) · 순서(위/아래 화살표) · 바로 열기. 위쪽 탭 · 돌아가며 보기 · 처음 화면이 이 순서와 보이는 화면만 따릅니다 (하나는 늘 보임). 탭이 모니터 폭에 안 들어가면 시계 → 탭 글자 → 로고 순으로 줄입니다.
  - 마우스 · 터치 모니터로 누르며, 눌러도 포커스를 가져가지 않아 덱 단축키가 게임으로 그대로 갑니다. 작업 표시줄 · Alt+Tab 에 나오지 않습니다.
  - DeckNow 창 › 서브 모니터: 모니터 고르기 · 처음 화면 · 덱 프리셋 · 돌아가며 보기(10초~5분) · 항상 위 · DeckNow 가 켜질 때 자동으로 열기(고른 보조 모니터가 연결되어 있을 때만). 트레이 메뉴 · 아래 막대 버튼으로 열기/닫기, 오른쪽 위 ✕ 로 닫기, ⚙ 로 DeckNow 창.
  - 모니터 케이블이 빠지면 주 화면을 덮지 않도록 스스로 닫습니다. 모니터가 하나뿐이면 열기 전에 확인합니다. 세로 모니터도 맞춰 배치합니다.
- **서브 모니터 테마별 모양**: 테마마다 서브 모니터의 배경 · 위쪽 막대 · 탭 · 카드 · 버튼 · 덱 버튼이 다르게 그려집니다 — 기본(Windows 11) 미카 배경 · 알약 표시, 라이트(Windows 10) 각진 타일 · 밑줄 탭 · 이름은 왼쪽 아래, 올드(Windows 7) 에어로 유리 · 광택, 클래식(XP) 파란 작업 표시줄 · 초록 시작 단추 · 작업 창 카드 · 입체 버튼, 리퀴드(macOS) 배경 그림 · 유리 카드 · 캡슐 탭 · 앱 아이콘 모양 버튼, 오픈소스(Ubuntu) 헤더바 · 둥근 카드. 심플 테마는 그대로입니다.
- **서브 모니터 시계 모양 5가지**: 디지털 · 아날로그(초침 · 눈금 · 숫자) · 스탠바이(꽉 찬 큰 숫자) · 플립(숫자 카드) · 미니멀(가는 숫자 + 초 막대). '테마에 맞춤' 이면 테마마다 어울리는 시계를 씁니다. 초 표시 · 24시간제를 켜고 끌 수 있고 위쪽 막대 시계도 따라갑니다.
- **서브 모니터 번인 방지**: 픽셀 이동(3분마다 화면 전체를 9곳으로 3/6/10px 옮김 · 누르는 위치는 그대로 맞음), 위쪽 탭 자동 숨기기(20초), 안 만지면 어둡게(시간 · 밝기).
- **서브 모니터 위쪽 탭 숨기기 시간 · 빈 자리 채우기**: 서브 모니터 › 번인 방지 › 위쪽 탭 에서 숨기는 시간(5 · 10 · 15 · 20초)을 고르고, '숨기면 빈 자리 채우기' 를 켜면 탭이 숨는 동안 모든 화면이 위까지 늘어납니다 (숨긴 상태의 첫 누름은 탭만 다시 띄움).
- **서브 모니터 화면 보호기**: 떠다니는 시계 · 검은 화면 · 별 · 오로라. 안 만지면 정한 시간 뒤 켜지고, 누르거나 마우스를 움직이면 돌아옵니다(깨운 누름은 버튼으로 가지 않음). 설정 페이지의 '미리 보기' 로 바로 볼 수 있습니다. 화면 보호기 동안에는 PC 정보를 읽지 않습니다.
- **서브 모니터 자원 절약**: 화면 갱신 부드럽게 · 보통 · 절약(1초마다 · 정보 2배 느리게), 게임 중 아끼기(전체 화면 게임 · 영상이 앞에 있으면 2초마다만 다시 그리고 정보는 4배 느리게).
- **서브 모니터 세로 모니터 지원**: 서브 모니터 › 화면 모양 › 배치 방향(자동 · 가로 · 세로). 자동이면 세로로 세운 모니터에서 카드를 위아래로 쌓고 덱은 4열, PC 상태는 세로 모양으로 그립니다. 화면 돌리기(0° · 90° · 180° · 270°)로 Windows 에서 방향을 바꾸지 않은 세로 모니터에서도 바로 세워 쓸 수 있고, 누르는 위치도 같이 돌려 맞춥니다.
- **서브 모니터 위쪽 탭 모양**: 서브 모니터 › 화면 모양 › 위쪽 탭 모양 (아이콘 + 글자 늘 · 고른/마우스를 올린 탭만 글자 · 아이콘만 · 글자만). 탭이 남는 자리를 채워 오른쪽에 빈칸이 남지 않고, '늘' 모양은 세로 모니터 · 큰 글자에서 짧은 이름을 아이콘 아래에 써서 겹치지 않습니다.
- **서브 모니터 글자 크기**: 서브 모니터 › 화면 모양 › 글자 크기 (80~140%) · 알림 · 클립 · ReNow 줄 높이도 같이 늘어납니다.
- **서브 모니터 덱 글꼴**: 서브 모니터 › 덱 글꼴 에서 덱 버튼 글자(이름 · 글자 아이콘 · 슬라이더 %)만 다른 글꼴로 바꿀 수 있습니다. 기본은 DeckNow 글꼴을 따라갑니다.

### DeckNow 마이크 · 사운드보드
- **가상 케이블 원클릭 설치**: 새 페이지 **마이크 · 사운드보드** › 가상 케이블 'DeckNow' › **설치**. vb-audio.com 의 공식 VB-CABLE(무료 기부형, VB-Audio 제품) 파일을 받아 SHA-256 으로 확인한 뒤 VB-Audio 의 설치 창을 엽니다 — 그 창에서 'Install Driver' 만 누르면, DeckNow 가 장치를 찾아 이름을 **DeckNow**(마이크) · **DeckNow Speaker**(스피커 쪽)로 바꾸고 'Discord 마이크' 모드를 켭니다. 이름은 Windows 소리 설정의 '이름 바꾸기' 와 같은 방법이라 관리자 권한이 필요 없고 **원래 이름으로** 로 되돌릴 수 있습니다. 초기 설정 마법사(새 5단계 'DeckNow 마이크')와 태블릿 앱(설정 · 믹서)에서도 설치할 수 있습니다. VB-CABLE 라이선스에 따라 DeckNow 설치 프로그램에는 넣지 않고, 늘 VB-Audio 의 창으로 설치합니다.
- **내 마이크 + 사운드보드 → DeckNow 마이크**: 마이크를 **여러 개** 골라(각각 0~200%) 사운드보드와 섞어 가상 마이크 'DeckNow' 로 보냅니다. Discord · 게임 · OBS 에서 입력 장치로 'DeckNow' 를 고르면 됩니다. 덱의 '소리 재생' 과 태블릿 사운드보드는 자동으로 DeckNow 마이크로 들어갑니다 (끌 수 있음 · 음량 따로).
- **같이 듣기 (출력 여러 개)**: 사운드보드 소리를 내 스피커 · 헤드셋 여러 곳에서도 들을 수 있고, '내 목소리도 듣기' 로 변조를 확인할 수 있습니다.
- **태블릿을 PC 스피커로**: 이 모드를 켜면 Windows 기본 재생 장치를 DeckNow 케이블로 바꿔 PC 의 모든 소리를 태블릿에서 듣습니다 (태블릿에서 켜면 바로 듣기 시작). 고른 장치에서도 같이 들을 수 있습니다. 모드를 바꾸거나 DeckNow 를 끄면 원래 장치로 되돌립니다. 케이블이 하나라 'Discord 마이크' 와는 동시에 못 쓰며, 화면에서 이유를 알려 줍니다.
- **Windows 기본 장치 안내 · 되돌리기**: 지금 기본 재생/녹음 장치를 보여 주고, 'Windows 기본 녹음 장치를 DeckNow 로'(마이크를 고를 수 없는 앱용)를 켜고 끌 수 있습니다. 기본 재생 장치가 케이블로 남아 PC 소리가 마이크로 새는 등 잘못된 조합이면 경고와 **기본 장치 되돌리기** 버튼이 나옵니다.
- **음성 변조 (기본 끔)**: 높은 목소리 · 낮은 목소리 · 괴물 · 로봇 · 외계인 · 무전기 · 전화 · 동굴 · 메아리 프리셋과 **사용자 지정**(음높이 ±12 반음 · 로봇 · 메아리 · 울림 · 찌그러짐 · 저음/고음 자르기 · 음량). 마이크 목소리에만 적용되고, 음성 합성(TTS)이 필요한 효과는 없습니다.
- 태블릿 앱: 설정 › **DeckNow 마이크 · 가상 케이블**, 믹서 위쪽 **DeckNow 마이크** 버튼, 사운드보드 재생 장치에 'DeckNow 마이크로만'. 새 API `/api/voice`(기능 · 권한의 'DeckNow 마이크' 로 막을 수 있음).
- VB-CABLE 의 설치 프로그램은 설치하면서 케이블을 Windows **기본 재생 · 녹음 장치**로 바꿔 버립니다 (그대로 두면 PC 소리가 전부 마이크로 들어감). DeckNow 는 설치 창을 열기 전의 기본 장치를 기억했다가, 설치가 끝나면 (설치 창을 닫을 때까지 계속 지켜보며) 원래 장치로 되돌립니다. 처음 고르는 마이크 · 같이 들을 스피커도 설치 전 기본 장치입니다.
- VB-CABLE 4.5 는 재생 장치를 둘 만듭니다 ('CABLE Input' 과 'CABLE In 16ch'). DeckNow 는 2채널인 'CABLE Input' 만 쓰고 이름을 바꿉니다 (16ch 는 그대로).
- **지금 쓰는 출력 장치로도 듣기 (기본 켬)**: 'Discord 마이크' 모드에서 사운드보드 소리를 **Windows 기본 재생 장치**(지금 쓰는 스피커 · 헤드셋)에서도 들립니다. 기본 장치를 바꾸면 0.5초 안에 새 장치로 따라갑니다. 아래 '같이 듣기' 에서 고른 장치에서도 함께 들립니다. PC 의 마이크 · 사운드보드 페이지와 태블릿 설정 › DeckNow 마이크에서 끌 수 있습니다.

### 태블릿 앱
- **태블릿 앱은 가로로만**: 세로로 돌려도 화면이 가로로 남습니다 (가로 두 방향은 따라 돎). 세로용 배치(위아래로 쌓기)는 없앴습니다.
- **믹서 · 사운드보드 · WoL 이 각각 탭으로**: 믹서 탭에는 음량 조절(페이더)만 남고, **사운드보드** 탭은 화면 전체를 소리 버튼으로 씁니다 (화면 폭에 맞춰 2~8줄). **WoL**(PC 깨우기)은 설정에서 빠져 자기 탭이 생겼습니다. 기존에 탭 순서를 바꿔 둔 경우에도 새 탭은 믹서 뒤에 자동으로 들어갑니다.
- 사운드보드의 음량 · 재생 장치를 다른 탭에 다녀와도 기억합니다.
- **태블릿 앱 초기 설정**: 처음 설치하면 언어 → 테마 → 메뉴 · 성능 프리셋 → PC 연결(PIN) → 준비 완료. 설정 › 초기 설정 다시 하기.
- **태블릿 앱 메뉴 편집**: 메뉴 버튼을 꾹 누르면 위/아래(가로 막대는 왼쪽/오른쪽)로 옮기기 · 이 메뉴 숨기기 · 메뉴 편집. 메뉴 편집 창에서 손잡이를 끌거나 화살표로 순서를 바꾸고 눈 아이콘으로 숨긴 메뉴를 다시 보이게 합니다 ('설정'은 숨길 수 없음). 설정 › 메뉴 · 메뉴 머리글에서도 엽니다.
- **앱 안에서 업데이트**: 태블릿 앱을 켤 때 하루 한 번 GitHub 의 최신 릴리스를 확인해, 새 버전이면 화면 위에 알림 카드(바뀐 것 · **받아서 설치** · 변경 내역 보기 · 나중에)를 띄웁니다. '받아서 설치' 는 APK 를 앱 안에서 받아 Android 설치 화면을 엽니다 (처음 한 번은 '이 소스에서 가져온 앱 설치 허용' 을 켜야 함). 설정 › 정보 에도 업데이트 확인 · 받아서 설치 · '시작할 때 새 버전 확인 (하루 한 번)' 이 있습니다.
- **PC 와 버전이 다르면 안내**: 연결된 PC 의 DeckNow 와 태블릿 앱의 버전이 다르면 화면 위에 'PC 와 이 앱의 버전이 맞지 않습니다' 카드로 두 버전과 어느 쪽을 올려야 하는지 알려 줍니다 (앱이 낮으면 바로 업데이트 확인). PC 를 업데이트하면 2분 안에 사라지고, 설정 › 정보 에도 PC 버전이 보입니다.
- **주소 자동 전환 (LAN ↔ Tailscale 같은 VPN)**: PC 가 연결할 수 있는 주소를 전부(공유기 LAN · Tailscale · ZeroTier 등 VPN) 태블릿에 알려 주고, 태블릿은 저장해 둔 주소 중 응답하는 것으로 자동으로 바꿉니다 (LAN 먼저, 안 되면 VPN). 네트워크가 바뀌면(Wi-Fi ↔ 모바일 데이터) 바로 다시 확인하고, 요청이 연결 실패하면 다른 주소로 한 번 더 시도합니다.
  - 태블릿 'PC 연결 › 주소로 연결' 에 이미 페어링한 PC 의 다른 주소(예: Tailscale 100.x)를 넣으면 PIN 없이 그 주소를 더합니다. 저장된 PC 에 '(VPN)' · '다른 주소: … — 안 되면 자동 전환' 표시.
- **PC 깨우기 (Wake-on-LAN / Wake-on-WLAN)**: 태블릿 앱이 PC 가 켜져 있을 때 네트워크 어댑터 MAC 을 받아 두었다가, PC 가 응답하지 않으면 연결 화면의 **깨우기** 버튼(또는 설정 › PC 깨우기 › 지금 깨우기)으로 매직 패킷을 보내고 켜질 때까지 기다립니다.
  - 설정 › PC 깨우기: 어댑터별 준비 상태(매직 패킷 · 컴퓨터 깨우기 허용) · 빠른 시작 상태, **PC에서 켜기** 한 번으로 PC 에 UAC 창 → 어댑터 깨우기 설정 켜기 (+ 선택하면 빠른 시작 끄기).
  - 유선은 절전 · 최대 절전 · 꺼짐(BIOS 의 Wake on LAN 필요)에서, Wi-Fi 는 절전 상태에서만 깨웁니다.

### 시계 앱 (Wear OS · Xiaomi)
- **DeckNow Watch**: Wear OS 3+ 시계용 앱 (원형 · 사각). 홈(연결 상태) · 덱(버튼 · 토글 · 폴더 · 다이얼 누르기, 3초마다 덱 변경 반영) · 미디어(지금 재생 중, 재생 · 이전 · 다음, **크라운 · 베젤로 PC 볼륨**, 음소거) · 사운드보드 · 빠른 동작(리플레이 저장 · 음소거 · PC 잠금 · 모니터 끄기 · 절전은 두 번 눌러 확인). 한국어 · 영어.
- **연결 3가지**: PC 직접(시계 Wi-Fi 로 자동 검색 또는 주소 입력 + PIN 페어링, 폰 없이 동작) · 폰 경유(블루투스로 폰의 DeckNow 앱을 거쳐 PC 로) · 자동(직접 → 폰, 마지막에 된 길 먼저). Wi-Fi 는 앱을 연 동안만 씁니다.
- **폰 앱 — 시계 중계**: 폰 · 태블릿 앱이 시계 요청을 PC 로 전달합니다. 덱 · 미디어 · 볼륨 · 사운드보드 · 리플레이 · 잠금/모니터 끄기/절전만 허용하고 종료 · 재시작 · 파일 등 다른 API 는 막습니다 (덱 버튼의 이미지는 빼고 보냄).
- **Xiaomi Vela (미리보기 · 배포 파일 없음)**: Xiaomi Watch S3 · S4 · S5 / Redmi Watch 5 · 6 용 quick app (`android/vela`, PC 직접 연결). Xiaomi 의 Vela 에뮬레이터(Watch 5.0)에서 페어링 · 덱 · 미디어 · 사운드보드 · 빠른 동작을 시험했고 실제 시계는 아직입니다. Smart Band 8 Pro · 9 · 10 용 폰 경유 변형(Mi Fitness 를 거쳐 폰의 DeckNow 앱 → PC)은 Band 10 화면 크기(212×520)의 에뮬레이터와 실제 Band 10 + Galaxy 폰에서 동작을 확인했습니다 (밴드 앱 설치 파일은 아직 배포하지 않음). 폰 쪽 연결은 Xiaomi SDK 파일을 넣고 빌드할 때만 들어갑니다.
- 시계 앱: PIN 이 틀리면 PC 의 문구 대신 시계 언어로 'PIN 이 맞지 않습니다' 를 보여 줍니다 (Wear OS · Xiaomi 시계 · 밴드). 밴드는 PIN 키패드를 한 줄 4개로 크게 보여 줍니다.

### 고친 버그 (공개 전 시험에서)
- **마이크 · 사운드보드 페이지에서 설정을 바꿀 때마다 창이 멈춤**: 버그 — 모드 · 마이크 · 같이 듣기 · 음성 변조 등 무엇을 바꿔도 PC 창이 2~10초씩 멈췄습니다. 조건 — 오디오 장치가 많을수록 심함 (장치 이름을 읽을 때마다 장치 하나에 약 0.05초, 한 번 바꿀 때 이걸 여러 번 되풀이). 고침 — 장치 이름을 기억해 두고 Windows 가 장치가 바뀌었다고 알릴 때만 다시 읽습니다. 오디오 엔진을 다시 만드는 일은 창 밖(뒤)에서 누른 순서대로 처리하고, DeckNow 를 켤 때 마이크 믹서 준비도 뒤에서 합니다. 바꾸는 데 걸리는 시간 2~10초 → 0.1초 이하. 태블릿에서 바꿀 때도 같이 빨라졌습니다.
- **사운드보드 재생 장치 목록에 가상 케이블이 보임**: 버그 — 태블릿 사운드보드의 재생 장치 목록에 'CABLE In 16ch' 등 VB-CABLE 장치가 나왔습니다. 조건 — DeckNow 마이크(가상 케이블)를 설치한 PC. 고침 — 케이블 장치는 목록에서 빼고 'DeckNow 마이크로만' 으로 고르게 합니다.
- **'&' 가 들어간 글자가 사라짐**: 버그 — 'Voice & Video' 가 'Voice Video' 로, 장치 이름의 '&' 도 사라져 보였습니다. 조건 — 설명 글자 · 장치 이름에 '&' 가 있을 때 (WinForms 라벨이 '&' 를 단축키 표시로 읽음). 고침 — 설명 라벨은 글자를 그대로 보여 줍니다.
- **서브 모니터 글자가 버튼 · 카드 · 막대와 어긋남 (여러 곳)** — 조건: 번인 방지 '픽셀 이동' 이 켜져 있고(기본값) 화면이 옮겨진 때 — 수정: 화면을 먼저 그림 한 장으로 그린 뒤 그 그림째 옮겨 붙임. 전에는 도형만 옮기고 글자는 제자리였다가(1차), 고친 뒤에는 실제 화면에서 글자만 두 배로 옮겨졌음(2차). 이제 글자 · 아이콘 · 도형이 늘 함께 움직이고 옮겨서 빈 가장자리는 옆 색으로 채웁니다.
- **제거 › 사용자 데이터 전부 삭제 후 설정 폴더가 남던 문제 대비**: 지울 설정 폴더를 제거를 시작한 사용자 기준으로 정해 관리자 권한 쪽에 넘깁니다 (UAC 에서 다른 관리자 계정으로 올라가면 그 계정의 폴더를 보고 정작 사용자의 설정이 남을 수 있었음). 지울 때 읽기 전용을 풀고, 잠깐 잡혀 있으면 다시 시도하고, 지운 뒤 잠시 뒤 다시 확인합니다. 그래도 남으면 '남은 항목' 으로 알리고, 단계마다 %TEMP%\<앱>-uninstall.log 에 기록합니다.
- **태블릿 메뉴 편집에서 '설정' 의 눈 아이콘이 눌리는 것처럼 보임** — 조건: 메뉴 편집 창 — 수정: 숨길 수 없는 항목(설정)은 눈 아이콘을 흐리게.
- **서브 모니터 알림에 네모 상자가 섞임 · 앱 이름이 com.squirrel.Discord.Discord** — 조건: Discord 같은 앱의 알림(방향 제어 문자 포함) — 수정: 서식 문자를 빼고, 점으로 이어진 앱 ID 는 마지막 이름만 보여 줌. (개발 중 발견, 배포 전 수정)
- **제거해도 'Windows 시작 시 실행 — 관리자 · UAC 없음(서비스처럼)' 작업이 남음** — 조건: 시작 방식을 작업 스케줄러(task)로 둔 뒤 제거 — 수정: 작업을 Task Scheduler COM 으로 읽어 설치 폴더의 exe 인지 확인하고 지움 (schtasks /XML 출력을 UTF-16 으로 잘못 읽어 경로를 못 찾던 문제). 관리자 권한이 필요한 작업 · 방화벽 규칙 · 드라이버는 UAC 한 번으로 모아서 지우고, 남은 것은 완료 화면에 표시.
- **새 PC 에서 미니 모니터가 켜지지 않음** — 조건: PATH · scoop 에 FFmpeg 가 없고 ReNow 가 받은 것만 있음 — 수정: ReNow 의 FFmpeg 폴더도 찾음.
- **"포트 48101 를 열지 못했습니다 (address already in use)" 로 시작 실패** — 조건: 다른 DeckNow(다른 폴더 · 다른 프로필)가 같은 포트를 쓰고 있음 — 수정: 포트를 쓰는 프로세스를 찾아, DeckNow 면 끄고 다시 시작 · 다른 프로그램이면 이름을 보여 주고 끌지 묻기.
- **기능 허용 카드 글자가 옆 칸과 겹침** — 조건: 기본 창 폭(620) — 수정: 설명을 스위치 아래 줄로 옮겨 줄바꿈.
- **(설치 프로그램 개발 중) 조용히 제거하면 종료 코드가 -1 이고 uninstall.exe 가 남음** — 조건: /uninstall /S 로 기다리며 제거 — 수정: 기다리는 제거 프로그램 자신을 '실행 중인 앱' 에서 빼고, 잠긴 uninstall.exe 와 빈 폴더는 끝난 뒤 지움.

### 개발
- 테스트 프로필 전용 `--dev --dev-dry`: 미디어 키 · 볼륨 · 전원 · 덱 동작 · 소리 재생을 실제로 하지 않고 기록만 합니다(`/api/dev/calls`). 가짜 볼륨 · 지금 재생 중 · 사운드 목록을 돌려주고 마이크 믹서를 켜지 않아 Windows 기본 오디오 장치를 건드리지 않습니다.
