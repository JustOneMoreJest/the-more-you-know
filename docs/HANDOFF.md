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
Status: **ready for Codex** (branch `nexus-live-page`; the page must be on `main` first, the owner approves that)

Goal: first test of the **real Nexus page** (`tools/nexus/`, assets `?v=5`): connect panel, pairing, sign-in and live video, view only. It replaces the temporary test pages. URL: https://justonemorejest.github.io/the-more-you-know/tools/nexus/?v=5
Copilot tested it in desktop Chrome on Linux against the real companion with a test-pattern encoder: wrong code message, pairing, live video, zoom, disconnect, reconnect with the saved pairing. Never on a real iPhone or the real PC.

Steps for Codex (no admin needed; do not change PATH or firewall; Actions already runs the routine tests):
1. `git fetch origin && git checkout nexus-live-page && git pull`. Use the existing real config (suggest `libopenh264`, 30 fps, 4000 kbps, or NVENC 6000). `dotnet run -- serve` in `companion\Nexus.Companion`.
2. Owner, on the iPhone (Tailscale on): open the page (`?v=5`). Enter the PC address. The old test pairing is reused automatically; if not, type `pair` on the PC and use "First time? Pair this phone".
3. Report: does the panel look right in portrait and landscape, does Connect reach "Live", is the desktop picture centred and zoom/Fit still work, any text that is unreadable or buttons that are hard to tap, any zoom-on-focus when tapping the address box.
4. Error messages (owner reads each and says if it is clear): (a) wrong pairing code; (b) turn off the companion and tap Connect; (c) with video running, press Ctrl+Alt+Shift+D on the PC; (d) `revoke` the device then Connect; (e) set a wrong PC address.
5. Lock the phone for 30 seconds while live, unlock: report what the page shows and whether Reconnect works. Switch to another app and back for 10 seconds: same.
6. Tap Disconnect, then Reconnect. Report timing from tap to first picture.
7. Check the log for secrets; quit; confirm no leftover ffmpeg process. Optionally revoke the test device.
8. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `nexus-live-page-results`, and push. Do not merge.

Note for Codex: GitHub Actions now runs `dotnet test` on a Windows runner for every PR touching `companion/`. Do not spend time on routine test runs unless a task says so; focus on what Actions cannot do (real screen capture, the GPU, Tailscale, the iPhone, Windows key store).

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

Branch: nexus-live-page-results. Only this handoff document changed.

The owner tested the real Nexus page in iPhone Safari. Codex observed the Windows companion logs. The existing configuration used libopenh264 at 1280px and 15 fps. Routine tests were left to Actions as requested.

| Check | Result |
|---|---|
| Startup | The first start failed because Tailscale was stopped. After the owner connected it, the companion removed the leftover certificate key and listened on the Tailscale address. |
| Live page | The owner connected with the saved pairing and saw live desktop video. Both portrait and landscape looked fine. The owner did not separately report address-field zoom on focus. |
| Zoom and Fit | The owner suggested swiping to move the zoomed view around. Fit returns to the whole desktop. The owner would like easier panning while zoomed. |
| Lock and app switch | After locking for 30 seconds and switching apps, the page prompted Reconnect. |
| Disconnect and reconnect | The owner estimated less than one second to the first picture. |
| Wrong pairing code | Safari showed "That code didn't match. Check the code on the PC and try again." The PC logged WrongCode. |
| Emergency shortcut | Safari showed "The PC disconnected this phone." The PC logged the hotkey and video ending. |
| Companion stopped and wrong address | Both showed the same reachability message about Tailscale, the companion and the address. The owner restored the correct address and connected. |
| Revoked pairing | With approval, Codex revoked the test phone. Safari showed "The PC no longer trusts this phone. Pair again." The PC logged an unknown or revoked device. |

The companion quit. No companion, test ffmpeg process, listener or certificate marker remained. A limited log pattern scan found no apparent secrets; it is not a comprehensive audit. The phone needs pairing again for future use. No code, firewall or PATH changes were made.
## Questions for the owner

_(empty)_
