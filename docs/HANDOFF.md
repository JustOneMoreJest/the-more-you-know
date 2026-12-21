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
Status: **ready for Codex** (branch `encoder-licensing`)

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

Branch: `h264-results`. Only this handoff document changed.

Codex checked the FFmpeg release ZIP against the publisher's SHA-256 checksum. Windows Defender scans of the archive and executable completed with no matching detections. This does not prove the executable is harmless. Both `libx264` and `h264_mf` were listed. The Windows .NET build passed with 0 warnings and 0 errors. The server listened on the Tailscale address using the existing certificate, without administrator access or firewall changes.

The owner supplied Safari logs. Codex observed the PC console. Values below are cumulative ranges from the logs. The first two runs followed the requested Wi-Fi then mobile-data sequence, though the phone logs did not label the networks.

| Encoder / width / target kbps | Safari decoded FPS / kbps | PC send FPS / kbps | PC dropped |
|---|---|---|---|
| libx264 / 1280 / 2500, Wi-Fi | 15.0–15.2 / 2091–2281 | 14.7–15.0 / 2005–2265 | 0 |
| libx264 / 1280 / 2500, mobile data | 15.1–15.5 / 2319–2390 | 14.7–15.0 / 2247–2338 | 0 |
| libx264 / 960 / 1500, Wi-Fi | 15.0–15.3 / 1271–1400 | 14.7–15.0 / 1226–1395 | 0 |
| libx264 / 1920 / 5000, Wi-Fi | 15.0–15.4 / 4695–4760 | 14.7–15.0 / 4494–4706 | 0 |
| h264_mf / 1280 / 2500, Wi-Fi | 15.0–15.2 / 938–1515 | 12.7–14.7 / 779–1444 | 0 |

Safari reported zero decode errors in all supplied logs. FFmpeg warned that it had too few initial frames to estimate the input rate; streaming continued. The owner saw the cursor and described slight blur and a small acceptable delay on the initial stream. At 1920 width the picture looked sharper and delay improved, with a little more apparent blur. The Windows encoder looked much worse for both delay and text/video quality to the owner. These are subjective observations; latency was not timed.

During the 1920-width stream, Codex sampled total CPU across 16 logical CPUs. FFmpeg averaged 2.46% and peaked at 3.66% over 9 active samples. H264Spike averaged 0.18% and peaked at 0.78% over 10 samples. No established TCP endpoints for FFmpeg were observed during that sample. This was a limited observation, not a full security audit.

After Disconnect, no test FFmpeg process remained. After Ctrl+C, the listener and test FFmpeg process were both absent. The command wrapper returned exit code 1 on Ctrl+C, so a clean application exit code was not verified. No code fixes were made.
For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
