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
Status: **ready for Codex** (branch `fps-test`; settings only, no code changes)

Goal: find out whether a higher frame rate makes the mouse cursor and motion smoother on the iPhone. The cursor is drawn into the video, so it moves only as smoothly as the frame rate (15 fps today). Use the same video page as before.

Steps for Codex (no admin needed; do not change PATH or firewall; no code changes):
1. `git fetch origin && git checkout fps-test && git pull`. Back up `%LOCALAPPDATA%\NexusCompanion\config.json` to `config.json.bak`.
2. For each of these four settings, run `dotnet run -- serve` (in `companion\Nexus.Companion`), have the owner open `spike-video.html?v=1` on the iPhone, sign in, Start video, move the mouse and scroll a page for about 1 minute, then Stop and quit. Report for each: decoded fps and kbps lines, decoder errors, and the owner's opinion on cursor smoothness, sharpness and delay.
   a. `libopenh264`, Fps 15, BitrateKbps 2500 (baseline)
   b. `libopenh264`, Fps 30, BitrateKbps 4000
   c. `h264_nvenc`, Fps 30, BitrateKbps 4000
   d. `h264_nvenc`, Fps 30, BitrateKbps 6000
3. Note ffmpeg CPU (Task Manager) for each, and whether Dropped frames appear in the `Video ended` log line.
4. Restore `config.json.bak` (original: libopenh264, 15 fps) and delete the backup. Confirm no leftover ffmpeg or companion process.
5. Write results below, commit only `docs/HANDOFF.md` to a new branch `fps-test-results`, and push. Do not merge.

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

Branch: fps-test-results. Only this handoff document changed.

The owner tested all four settings in Safari on the iPhone and supplied the logs and visual impressions. Codex observed the PC logs and sampled ffmpeg CPU once per second for 60 seconds per run. CPU percentages are normalized across the whole PC. Delay was judged by eye.

| Setting | Phone log | ffmpeg CPU average / max | Owner impression |
|---|---|---|---|
| A: libopenh264, 15 fps, 2500 kbps | 1,500 frames, about 15 fps, 1,927–2,232 kbps, 0 errors | 1.76% / 3.61% | Cursor looked smoother to the owner, delay good. Titles and subtitles clear, smaller descriptions and comments blurry. |
| B: libopenh264, 30 fps, 4000 kbps | 3,000 frames, about 30 fps, 423–2,157 kbps, 0 errors | 3.79% / 8.19% | Best so far at this point. Cursor and quality good, delay felt nearly 1:1. Larger words easy to read; zoom may help smaller text. |
| C: h264_nvenc, 30 fps, 4000 kbps | 3,000 frames, ending at 29.5 fps and 3,930 kbps. One startup decoder error, then recovery. | 3.07% / 5.88% | Similar to B, with small words perhaps a little clearer. |
| D: h264_nvenc, 30 fps, 6000 kbps | 3,500 frames, ending at 29.6 fps and 5,835 kbps. One startup decoder error, then recovery. The page's error count was cumulative. | 3.70% / 6.84% | Owner's favorite. Everything looked a little better than the other settings. |

The PC reported zero dropped frames in each Video ended event. The two NVIDIA runs each showed a startup decoder failure on the phone. The phone also logged 1006 closes between runs as the server stopped; the cause was not independently established.

The original config was restored byte-for-byte from the backup and the backup was removed. The original setting is libopenh264, 15 fps, 2500 kbps. No companion or ffmpeg process or certificate cleanup marker remained. No code, firewall or PATH changes were made.
## Questions for the owner

_(empty)_
