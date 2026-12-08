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
Output: `work/out/DeckNow-<variant>-<version>.rpk` (`work/` is not committed; don't rename it to `build`/`dist`, the toolkit skips files under those folders).

## Status
- `watch`: builds with aiot-toolkit 2.0.5 and was tested on Xiaomi's Vela emulator (image vela-miwear-watch-5.0, 466×466) against a DeckNow host: address + PIN pairing (wrong PIN clears), deck (buttons, toggle state, folder + back, dial press), media (now playing, prev/play-pause/next, volume ±, mute), sound board (play, stop all), quick actions (sleep needs a second tap). Not yet tried on a real watch.
- `band`: builds, not run (no phone-side bridge yet, see below).
- The watch font has no ⌫ ⏮ ⏸ ⏭ glyphs: use the PNGs in `src/common/icons/`.
- Emulator: `npx aiot initEmulatorEnv` downloads ~745 MB from Xiaomi into `~/.vela/sdk`; `npx aiot createVVD` / `npx aiot start` (or AIoT-IDE).
- `band`: the phone side (receive interconnect messages in the DeckNow Android app via Xiaomi's wearable third-party SDK, hand them to `watch/WatchRelay.handle`) is not written yet: that SDK is distributed by Xiaomi, not public.
- Installing on a real device: Xiaomi documents developer install only for Watch S4 (AIoT-IDE); end users install through Mi Fitness only for apps Xiaomi lists.
- `interconnect` needs the quick app signed with the same key as the Android app (`sign/` pem files from the release keystore: never commit them).
