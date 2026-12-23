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
Status: **ready for Codex** (branch `audio-spike`; owner approves the push first)

Goal: a throwaway **audio spike** (`companion/audio-spike`, not part of the real companion) to answer three questions for the planned "hear the PC on the phone" feature: (1) can we capture what the PC plays; (2) can we mute the PC's speakers and still capture it ("phone only" mode: PC silent, phone hears it); (3) does Opus audio play on the owner's iPhone (iOS 27.2.1, which has WebCodecs `AudioDecoder`)?

What Copilot checked (Linux only): it builds on Windows targeting; with a test tone as the source, Chrome connected, decoded and played it: ~130 kbps (Opus, 48 kHz stereo, 128 kbps), 0 underruns, 0 decode errors. The Windows capture (NAudio 2.2.1, MIT) and muting code have never run. Concentus 2.2.3 does the Opus encoding. The page is served by the spike itself, so it is not on the public site. Plan for the real feature: one chosen source; outputs PC, phone or both (PC off = PC speakers muted while listening, and always restored on disconnect, exit or crash via `%LOCALAPPDATA%\NexusCompanion\audio-restore.json`).

Steps (no admin; ask the owner before any firewall change; the spike listens on port **8444**, token in the URL):
1. `git fetch origin && git checkout audio-spike && git pull`; `cd companion\audio-spike`.
2. `dotnet run -- list`. Report the output and input devices found (names only, no IDs needed).
3. **Mute test (the key question):** owner plays music/a video on the PC speakers, then `dotnet run -- mute-test`. Report the three "loudest sample" numbers and the RESULT line, and that the speakers are un-muted afterwards (the test restores them; check the PC volume icon anyway). If it says BAD, try the same with the other output device(s) from `list` (`--device <part of the name>`), and report each.
4. **Phone test, speakers on:** run `dotnet run -- serve --cert <crt> --key <key> --bind <tailscale ip>` like the earlier spikes (it prints a URL; the host in the URL must be the PC's Tailscale name that matches the certificate, not the bare IP). Owner opens the URL on the iPhone, taps Start, plays music on the PC. Report: does sound come out of the phone? Is it crisp? Any crackle or dropouts? Latency (clap or click something on the PC: how far behind)? The page shows kbps, buffered ms, underruns; report those after a minute.
5. **Phone only:** stop, rerun with `--phone-only`. While the phone is connected the PC should go silent; does the phone still hear it? After Stop/disconnect, do the PC speakers come back? Then kill the spike process abruptly (close the console window) and restart it: does it print "Restored the PC speakers"? (Check the PC is unmuted after the first kill too; if not, tell the owner.)
6. Lock the iPhone for 10 seconds with audio running, then unlock: what happens (keeps playing, stops, needs Start again)?
7. Optional: `--source tone` plays a 440 Hz test tone without any PC audio (useful to separate capture problems from phone problems). `--bitrate 64` to see if a lower rate is still good.
8. Check the log for secrets (the token appears in the console: do not paste it). Do not change code. Write results below, commit only `docs/HANDOFF.md` to `audio-spike-results`, push, do not merge. Close the spike when done.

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

Branch: `nexus-pointer-size-results`. Only the handoff document changed for these results.

The owner approved publishing the website and running the paired-phone test. PR #48 published the v24 website files. Codex verified v24 was live. The updated companion ran as a regular user. All 65 Windows automated tests passed.

| Check | Result |
|---|---|
| Pointer size and appearance | Owner reported, “this is perfection works just as intended and looks as intended to”. |
| Size relative to Windows cursor | The owner's overall approval indicates the new size met expectations. A separate numerical comparison was not reported. |
| Fit zoom and sideways keyboard | Included in the requested check; the owner reported the result looked as intended without separate details. |
| Windows Accessibility pointer-size change | Optional check not performed. |

The companion exited successfully and reported 1,215 frames sent and zero dropped. No companion or ffmpeg process or port 8443 listener remained. A limited scan of nine recent log lines found no common secret patterns. This was not a comprehensive audit.

No code changes were made for these results.
## Questions for the owner

_(empty)_
