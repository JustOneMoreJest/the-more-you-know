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
Status: **ready for Codex** (branch `h264-spike`)

Goal: measure H.264 video over the proven WSS path vs. the JPEG baseline (JPEG at 1280/60/10 was ~72 KB/frame, ~5 Mbps).
Program: `companion/h264-spike` (net8.0). It runs **ffmpeg** (a separate, free program) to capture the screen and encode
H.264, then forwards frames over WSS. View-only. Page: `tools/nexus/spike-h264.html` (WebCodecs; reads the codec from the stream).
Copilot tested only on Linux with ffmpeg's synthetic test source: the server produced 15 fps / ~2.7 Mbps, every frame decoded
in ffprobe, keyframes every 2 s. **Never run with the real desktop (gdigrab), on Windows, or in iPhone Safari.** Expect bugs.
Note: ffmpeg's `-draw_mouse 1` should include the cursor. The libx264 path outputs Constrained Baseline H.264.

Steps for Codex (no admin needed):
1. `git fetch origin && git checkout h264-spike && git pull`
2. **Ask the owner for approval, in plain language, before downloading ffmpeg.** It is a free, well-known video tool, downloaded as a zip
   (e.g. the "release essentials" build from https://www.gyan.dev/ffmpeg/builds/) and unzipped into `%USERPROFILE%\ffmpeg`.
   No installer, no admin, no system changes. It is used only for these measurements; the GPL build is not being shipped.
   Then check `ffmpeg -hide_banner -encoders` lists `libx264` and `h264_mf`.
3. `cd companion/h264-spike && dotnet build`. Report the result.
4. Run (reuse the cert in `$HOME\nexus-spike`; renew with `tailscale cert` if expired). Stop any other spike first:
   `dotnet run -- --cert $HOME\nexus-spike\pc.crt --key $HOME\nexus-spike\pc.key --bind <tailscale-ip> --port 8443 --ffmpeg $HOME\ffmpeg\bin\ffmpeg.exe`
   Show the owner the session token.
5. **Page hosting:** `spike-h264.html` is only on Pages after the owner merges `h264-spike` into `main`. Ask the owner to approve that
   merge (test page and test program only), and tell Copilot to do it, or the owner merges on github.com. Page URL after merge:
   https://justonemorejest.github.io/the-more-you-know/tools/nexus/spike-h264.html
6. Owner tests on iPhone Safari (Tailscale on), Wi-Fi and mobile data: Connect, Start video. If the page says it cannot decode, record the
   exact log text; that is an important result.
7. Record, for each run, the phone log (`decoded fps`, `kbps`, `errors`) and the PC console (`bitrate`, `dropped`, `send rate`), plus visible
   lag, text readability, and whether the cursor shows:
   - `--width 1280 --fps 15 --bitrate 2500` (default)
   - `--width 960 --fps 15 --bitrate 1500`
   - `--width 1920 --fps 15 --bitrate 5000`
   - `--encoder h264_mf --width 1280 --fps 15 --bitrate 2500` (Windows' built-in encoder; may fail or behave differently, report what happens)
8. Sample CPU use (Task Manager or a script) for `ffmpeg.exe` and the server **while streaming**, with the screen showing movement
   (e.g. a YouTube video). Report the percent of total CPU.
9. Test Disconnect and Ctrl+C: confirm `ffmpeg.exe` exits (no orphan process in Task Manager).
10. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `h264-results`, and push. Do not merge.

Known limits: GDI capture (`gdigrab`) cannot see UAC prompts or the lock screen, since nothing runs elevated. Up to one frame of added delay
comes from splitting on the next frame marker. If the network is slow the server drops frames until the next keyframe (reported as `dropped`).

## Results from Codex

Branch: `capture-results`, based on `d6d1efe` (PR #4 merged). This update changes only this handoff document.

Codex built `companion/capture-spike` on Windows with .NET SDK 8.0.428. Build passed with 0 warnings and 0 errors. The existing Tailscale certificate was valid. The server listened on the PC's Tailscale address without administrator access or firewall changes. The published page contained JPEG support.

The owner tested iPhone Safari. The following figures are from the phone log supplied by the owner and the PC console observed by Codex. Sizes are cumulative averages and varied with desktop content.

| Settings (width / quality / target FPS) | Phone | PC capture + encode | PC send rate / size |
|---|---|---|---|
| 1280 / 60 / 10, Wi-Fi | 9.2–9.4 FPS, 72 KB/frame | 36 ms | 9.1–9.3 FPS, 72 KB |
| 1280 / 60 / 10, mobile data | Connected after retry; 7.8 FPS at 250 frames, 72 KB/frame | 36 ms | 7.7 FPS at 250 frames, 72 KB |
| 960 / 50 / 15, Wi-Fi | 12.9 FPS, 42–52 KB/frame | 35–40 ms | 12.8–12.9 FPS, 42–52 KB |
| 1920 / 70 / 10, Wi-Fi | 9.2–9.4 FPS, 165–219 KB/frame | 30–32 ms | 9.2–9.3 FPS, 164–219 KB |

The owner switched off Wi-Fi during the first stream. Several mobile connection attempts failed with code 1006 before a successful retry. Codex reproduced HTTP 409 when a second connection was attempted while another was open. A lingering connection may explain the retries, but the original failure cause was not confirmed.

The owner forgot Task Manager. Codex sampled the server process for 90 seconds during the first test period. Peak was 1.4% and the overall average was 0.3% normalized across 16 logical CPUs. The interval included idle time, so the average is not streaming-only.

The owner played a YouTube video and compared the phone image side by side with the monitor. They noticed a very small delay and found it acceptable. Text was quite small; readability was not closely inspected and no preferred setting was reported. Cursor visibility and protected/overlay content were not separately tested. The server was stopped with Ctrl+C and the listener was gone. The command wrapper returned exit code 1, so a clean application exit code was not verified. No code changes were made.

For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
