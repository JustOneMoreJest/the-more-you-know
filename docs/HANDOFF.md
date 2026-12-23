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
Status: **ready for Codex** (branch `nexus-pointer-only`; owner approves the push first)

Goal: test the drawn pointer as the **only** pointer. The companion now starts ffmpeg with `-draw_mouse 0` when `AllowInput` is true (it stays `1` when input is off, because the phone gets no pointer reports then). The Pointer toggle is gone; the arrow is smaller than before (page `?v=22`). The companion also reports which standard cursor is showing (`shape` in the cursor message: arrow, ibeam, hand, wait, cross, resize-*, move, no, hidden) and the page draws a matching icon; custom cursors show as an arrow, a hidden cursor hides the arrow. **Restart the companion** (this is a companion change). 65 tests pass on Linux (new: `CaptureCursorTests`); never run on Windows or the phone.

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-pointer-only && git pull`; `dotnet test` in `companion\Nexus.Companion.Tests`, then run the companion. Owner on iPhone at `?v=22` (re-pair if Connect is inactive).
2. Is there now exactly one pointer? Is the arrow size good (smaller than before)? Is it clearly visible on light and dark areas?
3. Does the arrow match where clicks land? Move the PC's own mouse: does the arrow follow it too?
4. Does the arrow show up right after connecting, before anything is touched? (It may only appear after the first mouse move; report.)
5. Shapes: hover over a text box in Notepad (I-beam), a link in a browser (hand), a window edge (resize arrows), and an app that is busy (hourglass). Does the arrow change to match? Are the icons recognisable and the right size? Does the hotspot (the exact click point) feel right for each?
6. Zoomed in, and sideways with the on-page keyboard: still fine?
7. Optional, ask the owner first: set `"AllowInput": false` in `%LOCALAPPDATA%\NexusCompanion\config.json`, restart: does the video show the PC's pointer again (view-only)? Restore the setting afterwards.
8. Do not change code. Write results below, commit only `docs/HANDOFF.md` to `nexus-pointer-only-results`, push, do not merge.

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

Branch: `nexus-pointer-results`. Only the handoff document changed for the results.

The owner approved publishing the website files and running the paired-phone test. PR #43 had a documentation conflict, so the approved website-only PR #44 was merged. Codex verified v19 was live and the scripts matched the branch and passed syntax checks. The companion ran as a regular user.

Connect initially appeared inactive on the iPhone. An isolated Edge check showed the button responding, and the PC was listening. The phone needed pairing again. The owner reported that pairing with a new one-time code worked.

| Check | Owner's report |
|---|---|
| Pointer alignment | A slight double pointer was visible. The large drawn arrow seemed closer to the true position. |
| Drag and tap | Felt fine. |
| Zoom | Arrow appeared to retain its size. |
| Sideways keyboard | Pointer still worked horizontally. |
| Pointer toggle and reconnect | Arrow reappeared after toggling and reconnecting. |
| Layout | The drawn cursor felt too large. The owner considered everything else good. |

Light and dark background visibility were not separately described. A smaller drawn arrow is suggested for a future iteration. No code was changed for this test.

The companion exited successfully. Its two video sessions reported 3,747 and 1,969 frames sent, with zero dropped in each. No companion or ffmpeg process or port 8443 listener remained. A limited scan of 18 recent log lines found no common secret patterns. This was not a comprehensive audit.
## Questions for the owner

_(empty)_
