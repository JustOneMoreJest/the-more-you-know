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
Status: **ready for Codex** (branch `nexus-pointer-size`; owner approves the push first)

Goal: test the drawn pointer's **true size**. The owner wants it 1:1 with the Windows cursor, or only a hair bigger. The companion now reports the Windows cursor width (`GetSystemMetrics(SM_CXCURSOR)`, usually 32 px at 100% scaling) converted to video pixels as `size` in each cursor message; the page draws the arrow at that size (times 1.1) in the same space as the picture, so it scales exactly with the picture and zoom. Page `?v=24`. **Restart the companion.** 65 tests pass on Linux (the test now checks `size`); not yet run on Windows or the phone.

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-pointer-size && git pull`; `dotnet test` in `companion\Nexus.Companion.Tests`, then run the companion. Owner on iPhone at `?v=24`.
2. Zoom in to 100% or more and compare the drawn arrow with the real Windows cursor (take a PC screenshot without the cursor if needed, or compare to other icons/text). Is it the same size, a hair bigger, or still off? Which way and roughly how much?
3. Check at Fit zoom and sideways with the keyboard open: does it stay proportionate to the picture?
4. Optional, ask the owner first: Windows Settings > Accessibility > Mouse pointer and touch: make the pointer larger. Does the drawn one grow too? (Windows' own size setting may not be reflected by SM_CXCURSOR; report what happens, then restore the setting.)
5. If Windows display scaling is above 100%, report that value and whether size and alignment look right.
6. Do not change code. Write results below, commit only `docs/HANDOFF.md` to `nexus-pointer-size-results`, push, do not merge.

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

Branch: `nexus-pointer-only-results`. Only this handoff document changed for the results.

The owner approved publishing the website files and testing remote input and view-only mode. PR #46 published the website-only changes. Codex verified v22 and the cursor-shape script were live. All 65 Windows automated tests passed using existing packages.

| Check | Result |
|---|---|
| Normal pointer | Owner reported everything worked. The arrow was visible immediately, before moving the mouse, as long as the Windows cursor was visible. |
| Size | Owner still finds the drawn cursor a little too large. They prefer roughly the same size as the Windows cursor or slightly larger. |
| Shapes, zoom, sideways and click alignment | Owner reported general success. Individual shape and hotspot observations were not separately described. |
| View-only | Owner confirmed the video showed the physical Windows cursor, phone mouse control was greyed out, and only the PC mouse could move it. |

The companion was restarted with a temporary view-only settings copy. It exited successfully, the copy was removed, and the original settings remained unchanged with input enabled by default. No companion or ffmpeg process or port 8443 listener remained. A limited scan of 39 recent log lines found no common secret patterns. This was not a comprehensive audit.

No code changes were made for the test. Cursor size remains a requested improvement.
## Questions for the owner

_(empty)_
