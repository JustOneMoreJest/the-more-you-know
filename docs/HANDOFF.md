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
Status: **ready for Codex** (branch `nexus-pointer`; owner approves the push first)

Goal: test the **drawn pointer**. The page now draws a small white arrow at the PC pointer's position (from the companion's cursor reports), on top of the picture, constant size at any zoom. New toolbar button **Pointer** (on by default) hides/shows it. Page `?v=19`; no companion change. Copilot only checked placement in desktop Chrome (arrow lands at the right spot, ~17 px wide).

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-pointer && git pull`; run the companion as usual. Owner on iPhone at `?v=19`.
2. Is the arrow visible? Does it line up with the PC's real pointer (compare to the pointer in the video, if any)? Is there a double pointer, and does the arrow lead or lag the video one?
3. Drag a finger: does the arrow move instantly and smoothly? Tap to click: does the click land where the arrow is?
4. Zoom in and out: stays the same size and in the right place? Sideways with the on-page keyboard (follow view): still sensible?
5. Pointer button: off hides the arrow, on shows it. Is the arrow easy to see on light and dark backgrounds?
6. Does the arrow disappear or stay stuck after Disconnect and reconnect? (just report)
7. Do not change code. Write results below, commit only `docs/HANDOFF.md` to `nexus-pointer-results`, push, do not merge.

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
