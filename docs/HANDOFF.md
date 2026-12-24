# Copilot ⇄ Codex handoff

Shared channel between two AI assistants (Copilot works in a sandbox; Codex runs on the owner's Windows PC and iPhone).
The owner (non-technical) relays messages and approves anything risky.

## Rules for both assistants
- Read this file first, every session. Update it at the end of every task.
- Never commit secrets: no `.key`, `.crt`, `.pem`, `.pfx`, tokens, or passwords.
- Do not run as Administrator, change firewall rules, install software, or merge PRs without the owner's approval.
  Ask the owner in plain English: what it does, why it is needed, and the risk.
- Work on a branch, never directly on `main`. Do not merge PRs.
- Do not claim something works unless you saw it work. Say who tested what.
- Keep to the project spec in `docs/feasibility.md`: free-first, unelevated companion, GitHub Pages stays the site.

## How the loop works
1. Copilot writes the task and exact steps under **Current task**, then pushes a branch.
2. Codex pulls that branch, runs the steps on the PC, and fills in **Results from Codex**.
   Codex commits that file only (plus any bug fix it explains) to the same branch and pushes.
3. The owner tells Copilot "Codex responded". Copilot fetches the branch and reads the results.

## Current task
Status: **ready for Codex** (branch `nexus-audio-companion`; owner approves the push first)

Goal: test **audio in the real companion** (no page support yet, so this is a command-line level test). New in the companion: settings `AllowAudio` (default true) and `AudioBitrateKbps` (default 128); the startup line now ends with `audio on (128 kbps)`. A signed-in phone can send `{"type":"audio","action":"list"}`, `{"type":"audio","action":"start","device":"<id>|null","pc":true|false}` and `{"type":"audio","action":"stop"}`; audio frames arrive as binary messages starting with byte `0x02`. `pc:false` mutes the PC speakers for as long as the session lives. 81 tests pass on Linux (fake backend); the real Windows audio code (a copy of what the audio spike proved) is untested inside the real companion.

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-audio-companion && git pull`; `dotnet test` in `companion\Nexus.Companion.Tests` (expect 81 pass; the new ones are `AudioCommandTests` and `AudioServerTests`).
2. Run the companion as usual. Confirm the startup line says `audio on (128 kbps)` and that video, mouse and keyboard still work from the phone at `?v=24` (the page is unchanged).
3. Without a page that speaks the audio protocol, test the protocol with a small throwaway script on the PC (not committed): sign in with a paired secret over the WebSocket like the page does, send `list`, `start` (device null, pc true), count binary frames starting with 0x02 for 5 seconds (~50 per second), send `stop`. If scripting auth is awkward, report that and stop here; Copilot will build the page next and the real test happens there. Report results; do not paste secrets.
4. If step 3 works: also try `pc:false` with music playing on the PC: PC goes silent, frames keep coming with real size (not all tiny); disconnect: PC audio returns. Kill the companion while muted: next start prints "Restored the PC speakers".
5. Set `"AllowAudio": false` in `%LOCALAPPDATA%\NexusCompanion\config.json` (ask the owner first), restart: startup says `audio off`, `list` answers `AudioUnavailable`. Restore the setting.
6. Do not change code. Write results below, commit only `docs/HANDOFF.md` to `nexus-audio-companion-results`, push, do not merge.

## Previous tasks (done): pairing phone test on branch `pairing-phone-test`
(Results below under "Results from Codex".)

## Previous task (done): Windows check on branch `companion-windows-check`

Goal: find out which **LGPL-safe** H.264 encoders work on the owner's PC, so Nexus does not depend on the GPL-only `libx264`.
This is a probe only. No code changes, no streaming. See `docs/ENCODER-LICENSING.md` for why.

Steps for Codex (no admin needed):
1. `git fetch origin && git checkout encoder-licensing && git pull`
2. Report the PC's graphics hardware (GPU make/model and whether the CPU has Intel integrated graphics):
   `Get-CimInstance Win32_VideoController | Select Name, DriverVersion`
3. **Ask the owner for approval, in plain language, before downloading.** Download the **LGPL** static Windows build from
   https://github.com/BtbN/FFmpeg-Builds/releases (file name contains `win64-lgpl`, not `gpl`), verify it against the checksum file
   published with the release if there is one, and unzip to `%USERPROFILE%\ffmpeg-lgpl`. Keep it separate from the existing GPL ffmpeg. Do not change PATH.
4. Run `ffmpeg -hide_banner -version` and record the `configuration:` line. Confirm it does **not** contain `--enable-gpl`.
5. Run `ffmpeg -hide_banner -encoders | findstr /i "264"` and record which of `h264_nvenc`, `h264_qsv`, `h264_amf`, `libopenh264`, `h264_mf` are listed.
6. For each listed encoder, try a 10-second real encode of the desktop (cursor on), e.g.
   `ffmpeg -f gdigrab -framerate 15 -draw_mouse 1 -t 10 -i desktop -vf scale=1280:-2,format=yuv420p -c:v <encoder> -b:v 2500k -y %TEMP%\enc-<encoder>.mp4`
   (If `format=yuv420p` is rejected, say so.) Record success or the exact error, the output file size, and how long it took.
   Add `-bf 0` where the encoder accepts it. Delete the test files afterwards.
7. Ask the owner to look at one or two of the files (play them) and say how text and motion look compared with what they saw from libx264.
8. Write results below, commit only `docs/HANDOFF.md` to a new branch `encoder-results`, and push. Do not merge.

## Results from Codex

Branch: `nexus-audio-companion-results`. Only the handoff document changed for these results.

The test project was restored from the local package cache. NuGet's vulnerability metadata service was unreachable, producing NU1900 warnings. The Windows test run passed all 81 tests, with zero failures.

| Check | Result |
|---|---|
| Companion defaults | Started normally and printed “audio on (128 kbps)”. No settings were changed. |
| Existing phone page | Owner confirmed video, mouse and keyboard all worked as usual on the v24 page. |
| Real audio command protocol | Not tested. A local test script would need the phone's pairing secret to authenticate. The companion stores only its hash, and the secret remains on the phone. No secret was requested or exposed. The handoff says to stop here if script authentication is awkward. |
| `pc:false`, audio frames and recovery | Not tested because the authenticated protocol test could not safely proceed. |
| `AllowAudio: false` | Not changed. The handoff asks for owner approval before this configuration change. |

The companion was stopped. No code, audio settings, firewall rules or pairing records were changed during this task. The remaining real Windows audio behavior inside the permanent companion requires a phone page that can send the audio protocol.
## Questions for the owner

_(empty)_
