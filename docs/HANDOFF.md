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
Status: **ready for Codex** (branch `encoder-compare`)

Goal: live phone test of the LGPL-safe encoders in `companion/h264-spike`, compared with the libx264 numbers already recorded.
New in this branch: `--encoder h264_nvenc` and `--encoder libopenh264`. Copilot only tested that the program builds and that the
AUD-insert filter works on libx264 output on Linux. **The NVENC and OpenH264 arguments have never been run.** Expect bugs; report exact ffmpeg errors.
The page `tools/nexus/spike-h264.html` is already on Pages, so no page merge is needed. The test program runs from this branch.

Steps for Codex (no admin needed):
1. `git fetch origin && git checkout encoder-compare && git pull`
2. `cd companion/h264-spike && dotnet build`. Report the result.
3. Use the LGPL ffmpeg already in `%USERPROFILE%\ffmpeg-lgpl` (if it was deleted, ask the owner before re-downloading BtbN's `win64-lgpl` release).
4. Run (reuse the cert in `$HOME\nexus-spike`; renew with `tailscale cert` if expired). Show the owner the session token each time:
   `dotnet run -- --cert $HOME\nexus-spike\pc.crt --key $HOME\nexus-spike\pc.key --bind <tailscale-ip> --port 8443 --ffmpeg $HOME\ffmpeg-lgpl\bin\ffmpeg.exe --encoder <encoder> --width 1280 --fps 15 --bitrate 2500`
5. Owner opens https://justonemorejest.github.io/the-more-you-know/tools/nexus/spike-h264.html on the iPhone (Tailscale on), Connect, Start video.
   If the page cannot decode, record the exact log text. Test `h264_nvenc` first, then `libopenh264`.
   Use Wi-Fi first; for `h264_nvenc` also try mobile data.
6. Record for each run: phone log (`decoded fps`, `kbps`, `errors`), PC console (`bitrate`, `dropped`, `send rate`), any ffmpeg warnings or errors,
   whether the cursor shows, and the owner's plain-words view on text sharpness and delay compared with the earlier libx264 stream.
   Earlier libx264 at 1280/2500 for reference: 15 fps, about 2.1-2.4 Mbps, 0 dropped, 0 errors, ffmpeg CPU about 2.5%.
7. Sample CPU for `ffmpeg.exe` and, if easy, GPU "Video Encode" use (Task Manager > Performance > GPU) while streaming something with movement.
8. Check that Disconnect and Ctrl+C leave no `ffmpeg.exe` running.
9. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `encoder-compare-results`, and push. Do not merge.

## Previous task (done): encoder probe on branch `encoder-licensing`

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
