# Status

Levels: **Planned → In development → Implemented → Tested → Verified**.
*Tested* = run by an agent in a dev environment. *Verified* = run by the owner on real devices.
Nothing is removed from the plan; unfinished features stay listed here.

## Website
| Feature | Status | Notes |
|---|---|---|
| GitHub Pages hosting (from `main`, `/`) | Verified | Legacy build, no build step |
| Tool Belt home page (`tools/registry.json`) | Implemented | Not yet checked on real devices |
| Nexus interface shell (layout + preview controls only) | Implemented | No networking; controls change a preview |
| Mobile and desktop responsiveness, browser compatibility | Planned | Check on iPhone Safari and desktop |

## Nexus: networking and streaming
| Feature | Status | Notes |
|---|---|---|
| Pages → Tailscale → Windows WSS (iPhone, Wi-Fi + mobile data) | Verified | `docs/feasibility.md` |
| Desktop capture + stream, JPEG baseline | Verified (spike) | Temporary spike |
| H.264 over WebSocket + WebCodecs | Verified (spike) | Temporary spike; ffmpeg licensing unresolved |
| WebRTC | Planned (deferred) | Revisit only if poor networks need it |
| Adaptive streaming, network recovery | Planned | |

## Nexus: control and sessions
| Feature | Status |
|---|---|
| Touch input: trackpad-style mouse (drag moves, tap clicks, two-finger tap right-clicks, two-finger drag scrolls, tap-then-drag holds the button) | Tested (owner-reported on iPhone: move, click, double-tap, two-finger scroll, pan with Mouse off; text selection finicky, owner would prefer one-finger scroll). Keyboard typing is Tested for text (owner-reported on iPhone + real PC: sentences, é, emoji, native Backspace/Enter work). The Esc/Tab/arrow/Del buttons did nothing in the test (fix in `?v=12`, untested). The picture is small while typing in portrait. Shortcuts are Tested (owner-reported: Copy/Paste/Cut/All/Undo, Ctrl+A, Shift+arrow, Esc/Tab/arrows/Del all work, no stuck modifiers; Alt+Tab only partly confirmed). Sideways layout with the keyboard open was broken in the test (picture too small); the floating keys in `?v=14` did not fix it (picture still too small); `?v=15` follows the PC pointer (owner-reported: followed nicely, no jumping) but the picture was still small; `?v=16` enlarges it to 2x and keeps the keyboard open when the picture is touched sideways, untested. Long press and a phone-drawn cursor are still Planned |
| Zoom, fit-to-screen, collapsible toolbar (real, connected) | Planned |
| One active session, disconnect from either side, optional inactivity timeout | Planned |
| Local PC input priority (phone movement ignored while the PC mouse is moving; 1.5 s hold) | Tested (owner-reported on the real PC: the PC mouse wins and the phone resumes; 1.5 s not timed). Graduated suspension still Planned |

## Nexus: devices and security
| Feature | Status |
|---|---|
| QR pairing, trusted devices, per-device permissions, default policy | Planned |
| Automatic Access and Local Approval modes | Planned |
| Windows-side security settings with password | Planned |
| Short-lived credentials, rotation, revocation, rate limiting | Planned |
| Allowed / restricted / prohibited operations | Planned |
| Suspicious-activity detection | Planned |
| Emergency disconnect (hold INSERT, configurable) and Panic Lock | Planned |
| Local security logging | In development (basic log file with secret masking exists; security events not yet logged) |
| Face ID / passkeys (optional) | Planned (investigate) |

## Nexus: file transfers
| Feature | Status |
|---|---|
| Browse authorized folders, upload, download, copy, move | Planned |
| Progress, cancel, history, staging, size limits | Planned |

## Windows companion
| Feature | Status |
|---|---|
| Production companion (unelevated, .NET): settings file, local logging with secret masking, ffmpeg licence/encoder check (`companion/Nexus.Companion`) | Tested (19 automated tests pass on Linux and on Windows; `check` verified on Windows by Codex/owner) |
| Pairing core: one-time codes, trusted-device store, revoke (`docs/PAIRING.md`) | Implemented (25 tests pass on Linux; no network or UI yet; not run on Windows) |
| Companion server: pairing + sign-in over WebSocket, console pair/list/revoke/disconnect, revoke kicks live device (`serve`) | Tested (31 tests pass on Linux and Windows; pairing, sign-in, disconnect, revoke and wrong-code limit worked over Tailscale TLS from an iPhone, Codex/owner-reported; 1006 closes unexplained, cert key storage unresolved) |
| Emergency disconnect (console `disconnect` tested; global hotkey Ctrl+Alt+Shift+D tested on Windows + iPhone (Codex/owner-reported); tray button and Panic Lock not yet) | In development |
| Production companion: video streaming (ffmpeg capture + OpenH264/NVENC over the signed-in connection, view only) | Tested (37 tests pass on Linux and Windows; real desktop video to iPhone Safari: OpenH264 ~15 fps, 0 decoder errors, ~2% CPU; NVENC looks clearly sharper but still has one start-up decoder error; restart, hotkey and ffmpeg-kill recovery work; Codex/owner-reported, latency not measured) |
| Nexus: on-page PC-style keyboard (`?v=17`; the Keyboard button opens it, its Caps key toggles capitals) | Codex/owner-reported: works on an iPhone against the real PC, including shortcuts (details not measured). Caps Lock key replaces the Phone key (`?v=18`, in development: logic checked with a fake page only, not on an iPhone) |
| Nexus: drawn PC pointer replaces the captured one (`?v=24`; no toggle; changes shape; sized from the Windows cursor size reported by the PC, about 10% larger than the real one) | Codex/owner-reported: works on iPhone with the real PC, size "as intended"; 65 tests pass on Windows. Windows' larger-pointer accessibility setting not tested
| Production companion: mouse input (move, click, right click, scroll, drag; `AllowInput` setting; buttons released if the phone drops) | Tested (51 tests pass on Linux; owner-reported on the real PC: pointer speed and feel excellent, clicks aligned, double-click opens folders, AllowInput=false works; text selection felt finicky; the local mouse overrides the phone mouse; second monitor and Windows scaling above 100% not tested) |
| Nexus page: connect panel, pairing, sign-in, live video (`tools/nexus/`, replaces the test pages) | Tested (iPhone Safari + real PC, Codex/owner-reported: connect, live video, portrait/landscape, error messages, reconnect <1 s, hotkey, revoke; lock/app-switch needs manual Reconnect; swipe-to-pan while zoomed added, awaiting phone check) |
| Nexus page: Sound panel (source picker, PC/phone outputs with at least one required, Listen/Stop, phone volume with Reset, Silent Mode fix, `?v=25`) | Tested (Codex/owner-reported on the real PC and iPhone: PC+phone, phone-only with notice, both-off refused, stop/disconnect restores PC audio, force-kill restored on restart, no audio complaints; not tested: microphone source (owner's mic is broken), Silent Mode in v25, latency measurement, phone-lock; a per-PC-device volume reset is not built, the Reset only resets the phone volume)
| Start Nexus desktop shortcut (`companion/launcher`: `Make Desktop Shortcut.cmd`, `Start Nexus.cmd`; runs the companion with `dotnet run -c Release`, no admin) | In development (written, not yet run on Windows; no autostart, tray icon or installer)
| Production companion: audio (`companion/Nexus.Companion/Audio.cs`; settings `AllowAudio`, `AudioBitrateKbps`; messages `audio` list/start/stop; one source, `pc` true/false chooses whether the PC speakers stay on; speakers always restored) | Tested (81 tests pass on Linux and Windows; real capture, muting and restore exercised end to end from the phone page, owner-reported)
| Audio to the phone (single source; outputs PC, phone or both; PC muted for phone-only and always restored): `companion/audio-spike` | Spike tested (Codex/owner-reported): Windows loopback capture works even with the speakers muted on the owner's PC (driver-dependent), Opus ~129 kbps plays on iOS 27.2.1 and keeps playing with the phone locked, speakers restored after disconnect and after a forced kill. iOS Silent Mode needs `navigator.audioSession.type = 'playback'`. Not yet in the real Nexus (planned: device choice, latency measurement, quality settings)
| Temporary spikes in `companion/spike`, `capture-spike`, `h264-spike`, `audio-spike` | Tested / Verified as spikes only |

## Automated checks
| Item | Status |
|---|---|
| GitHub Actions runs the companion tests on a Windows runner for each PR (`.github/workflows/companion-tests.yml`) | Tested (first run passed on a Windows runner, PR #24) |
