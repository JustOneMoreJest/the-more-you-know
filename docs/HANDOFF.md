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
Status: **ready for Codex** (branch `companion-windows-check`)

Goal: confirm the new `companion/Nexus.Companion` foundation works on **Windows**. It reads a settings file, writes a log, and inspects ffmpeg. It opens no network port.
Copilot ran 19 automated tests and the `check` command on Linux only. Never run on Windows.

Steps for Codex (no admin needed; do not change PATH or firewall):
1. `git fetch origin && git checkout companion-windows-check && git pull`
2. `cd companion` then `dotnet test Nexus.Companion.Tests`. Report passed/failed counts and any failure text.
3. `cd Nexus.Companion`, then use a **temporary config path** so the owner's real settings are not touched:
   `dotnet run -- init --config $env:TEMP\nc-test.json`
4. Edit that file: set `BindAddress` to the PC's Tailscale IP, `FfmpegPath` to `$HOME\ffmpeg-lgpl\bin\ffmpeg.exe`, `Encoder` to `h264_nvenc`.
   Run `dotnet run -- check --config $env:TEMP\nc-test.json`. Expected: licence LGPL, encoder available, "All checks passed", exit code 0. Report the output.
5. Negative checks (each should report a problem and exit non-zero; report what happened):
   a. `BindAddress` = `0.0.0.0`
   b. `FfmpegPath` = the older GPL ffmpeg in `$HOME\ffmpeg\bin\ffmpeg.exe` (if still present)
   c. `Encoder` = `libopenh264`
   d. Corrupt the JSON (delete a brace): it should print a readable error, not a crash.
6. Confirm the log exists at `%LOCALAPPDATA%\NexusCompanion\companion.log`, and that no session token or password appears in it.
7. Delete `$env:TEMP\nc-test.json`. Leave the log in place.
8. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `companion-windows-check-results`, and push. Do not merge.

## Previous task (done): encoder comparison on branch `encoder-compare`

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

Branch: encoder-compare-results. Only this handoff document changed. The existing LGPL FFmpeg executable matched the previously verified archive. No new downloads were needed. Windows build passed with 0 warnings and 0 errors using a local package source.

The owner supplied iPhone Safari logs. Codex observed the PC console. Rates are cumulative averages from the supplied logs. The NVENC runs followed the requested Wi-Fi then mobile-data sequence; the phone logs did not label the networks.

| Encoder / network | Safari decoded FPS / kbps | Safari errors | PC send FPS / kbps | PC dropped |
|---|---|---|---|---|
| h264_nvenc / Wi-Fi | 11.8–14.6 / 2037–2445 | 1 | 14.4–14.9 / 2404–2497 | 0 |
| h264_nvenc / mobile | 12.2–14.2 / 2145–2401 | 1 additional | 14.4–14.9 / 2404–2487 | 0 |
| libopenh264 / Wi-Fi | 15.0–15.2 / 824–1243 | 0 | 14.7–15.0 / 793–1240 | 0 |

NVENC reported `DECODER ERROR: Decoder failure` once at the beginning of each connection. Safari then configured the decoder again and continued. The codec was avc1.64001f. OpenH264 used avc1.42c01f. FFmpeg warned that the initial input had too few frames to estimate its rate. OpenH264 also warned that the requested profile changed to UNSPECIFIC and that bitrate cannot be controlled in the selected rate-control modes without enabling frame skip. Its actual bitrate was below the 2500 kbps target.

During NVENC streaming, FFmpeg averaged 1.38% total CPU and peaked at 2.28% over 9 active samples across 16 logical CPUs. H264Spike averaged 0.13%, peak 0.39%, over 10 samples. One matching GPU Video Encode counter sample was 1.2%. During OpenH264 streaming, FFmpeg averaged 1.99%, peak 3.00%, over 9 active samples; H264Spike averaged 0.09%, peak 0.24%, over 10 samples.

The owner described NVENC video quality as nice, with smaller chat text still a little blurry. Delay had improved again but remained worse than an earlier comparison. A precise latency was not measured. The owner found OpenH264 very similar to the other streams, with any difference negligible. No separate cursor observation was provided for this run.

After Disconnect and Ctrl+C, the listener and test FFmpeg process were absent. The command wrapper returned exit code 1 on Ctrl+C, so a clean application exit code was not verified. No code fixes, firewall changes, administrator access or merges were used.
For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
