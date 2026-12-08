# DeckNow for Xiaomi Vela (watch · band)

Small DeckNow remote for Xiaomi's own wearable OS (Xiaomi Vela / HyperOS wearables). Same PC host API as the tablet and Wear OS apps.

| Variant | Devices | How it reaches the PC |
|---|---|---|
| `watch` | Xiaomi Watch S3 / S4 / S5, Xiaomi S1 Pro, Redmi Watch 5 / 6 | `@system.fetch` over Wi-Fi straight to the PC (PIN pairing on the watch) |
| `band` | Xiaomi Smart Band 8 Pro / 9 / 9 Pro / 10 | Bands give apps no network. `@system.interconnect` → DeckNow phone app → PC |

Not possible: Mi Band 7 and older, Mi Watch Color / S1 / Lite and other RTOS models (no third-party apps), Redmi Watch 4 (no `fetch`).
Xiaomi Watch 2 / 2 Pro run Wear OS → use the Wear OS app (`android/wear`).

## Screens
Home (connection status) · Deck (buttons, toggles, folders) · Media (now playing, play/pause, prev/next, volume, mute) · Sound board · Quick actions (save replay, mute, lock, display off, sleep with confirm) · Connection (address + PIN keypad).

## Build
```
cd android/vela
npm install                 # Xiaomi aiot-toolkit 2.0.5
node scripts/build.js watch # or: band · add --release for a release build
```
Output: `build/out/DeckNow-<variant>-<version>.rpk`.

## Status
- Source only: not yet built with aiot-toolkit or tested on a Vela emulator / device.
- `band`: the phone side (receive interconnect messages in the DeckNow Android app via Xiaomi's wearable third-party SDK, hand them to `watch/WatchRelay.handle`) is not written yet: that SDK is distributed by Xiaomi, not public.
- Installing on a real device: Xiaomi documents developer install only for Watch S4 (AIoT-IDE); end users install through Mi Fitness only for apps Xiaomi lists.
- `interconnect` needs the quick app signed with the same key as the Android app (`sign/` pem files from the release keystore: never commit them).
