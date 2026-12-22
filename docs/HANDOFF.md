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
Status: **ready for Codex** (branch `video-stream`; the test page must be on `main` first, the owner approves that)

Goal: first real **video** test: `NexusCompanion serve` captures the desktop with ffmpeg (OpenH264 by default), and the iPhone shows it. View only; no input.
Copilot ran 37 tests on Linux with a fake encoder. The real ffmpeg capture (`gdigrab`), the encoder, and the iPhone decoding have never run together in the companion.
Phone page: https://justonemorejest.github.io/the-more-you-know/tools/nexus/spike-video.html (temporary, unlinked). Pair first on `spike-pairing.html` (the saved pairing is shared).
Protocol: after sign-in the phone sends `{"type":"video","action":"start"|"stop"}`; the PC replies `{"type":"video","state":...}` and sends binary frames `[1=keyframe|0] + H.264 Annex B`.

Steps for Codex (no admin needed; do not change PATH or firewall):
1. `git fetch origin && git checkout video-stream && git pull`; `cd companion` then `dotnet test Nexus.Companion.Tests`. Report counts.
2. Use the existing real config (Tailscale address, cert, LGPL ffmpeg, `Encoder` = `libopenh264`). `dotnet run -- serve`. Expect the Listening line to say `video: libopenh264 1280px 15 fps`. If it says "video disabled", report the warnings.
3. Owner: on the iPhone open the video page (`?v=1` if cached), enter the host, tap Sign in, then Start video. Report: does the desktop appear, the codec line, decoded fps and kbps lines, any DECODER ERROR, and whether the mouse pointer shows. Let it run 5 minutes while the owner scrolls a page and plays a YouTube video on the PC.
4. Watch the PC: CPU usage of ffmpeg and NexusCompanion (Task Manager), and the `Video ended (frames sent=…, dropped=…)` log line after Stop video.
5. Stop video then Start video again (twice). Then press the hotkey Ctrl+Alt+Shift+D while video runs: video must stop and the phone must show the close. Confirm no `ffmpeg` process remains afterwards.
6. Kill test (ask the owner first): while video runs, end the `ffmpeg` process from Task Manager. Expect the phone to show `Video error (VideoEnded)` and the companion to keep running; Start video must work again.
7. Repeat the video test once with `"Encoder": "h264_nvenc"`; report whether the start-up decoder error from the earlier spike still happens. Restore the setting afterwards.
8. Check the log for secrets (none expected) and that `ffmpeg` messages are logged as `[ffmpeg]` warnings. Quit and confirm no leftover process or certificate key file.
9. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `video-stream-results`, and push. Do not merge.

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

Branch: video-stream-results. Only this handoff document changed.

Windows automated tests passed, 37 passed, 0 failed, 0 skipped. The companion listened on the Tailscale address with libopenh264 at 1280px and 15 fps. The owner tested Safari on the iPhone and supplied the logs and visual observations.

| Check | Result |
|---|---|
| OpenH264 playback | Safari decoded 4,800 frames at about 15 fps with zero decoder errors. The owner could see the cursor; the split-window picture looked good at phone size, with room for sharper text. Delay was noticeable but small. |
| CPU | Five-minute whole-PC CPU sampling averaged 1.86% for ffmpeg (26 samples, maximum 2.49%) and 0.03% for NexusCompanion (30 samples, maximum 0.07%). The encoder was not running for every sample. |
| Restart and emergency shortcut | Repeated stop/start succeeded. The PC logged the hotkey disconnect and Safari reported clean close 1008. No companion ffmpeg child remained. |
| Encoder stop | Codex stopped only the verified test ffmpeg process. Safari reported VideoEnded; the companion remained running and the phone started video again successfully. |
| NVIDIA comparison | A separate temporary settings copy selected h264_nvenc. Safari reported one startup decoder failure, then decoded about 14.9 fps with no further errors through 2,800 frames, about 2.48 Mbps. The owner found video and clarity much better, the cursor choppy, and any delay very subtle, nearly 1:1 by eye. Delay was not measured. |
| Cleanup | The PC logged ffmpeg warnings and video-end events with zero dropped frames. No test ffmpeg process, listener, marker or new key file remained. The temporary settings copy was removed; the original encoder remained libopenh264. |

The log contained [ffmpeg] warnings. A limited pattern scan found no apparent secrets; this is not a comprehensive secret audit. No administrator access, firewall changes, installs or code changes were made. The phone also reported a 1006 close during the server switch; its cause was not independently established.
## Questions for the owner

_(empty)_
