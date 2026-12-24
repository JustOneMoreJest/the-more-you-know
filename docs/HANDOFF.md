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

Branch: `audio-spike-results`. The handoff and the spike's temporary test page changed. The test page change was retained at the owner's request so future spike runs request a playback audio session in iOS Safari.

NuGet restore completed for NAudio 2.2.1 and Concentus 2.2.3. The spike ran on Windows as a regular user. No firewall changes or Administrator access were used.

| Check | Result |
|---|---|
| Devices | One active default output, Headphones (High Definition Audio Device), unmuted at 100%. One active default microphone, Microphone (High Definition Audio Device). |
| WASAPI capture while muted | Default output peaks were 0.462 while unmuted, 0.439 while muted, and 0.639 after restore. Result: GOOD. The tool reported “Speakers muted now: False”. |
| iPhone Opus playback | Without a playback audio session, Safari decoded about 130 kbps with zero underruns and zero errors, but the owner heard nothing while Silent Mode was on. |
| Silent Mode fix | The test page now sets `navigator.audioSession.type = 'playback'` before creating AudioContext when the API exists. The owner heard the 440 Hz test tone with Silent Mode on, then said the real PC stream was “straight up perfect”. |
| Phone-only mode | Owner reported audio worked with the PC output muted. After normal disconnect, PC audio returned. |
| Abrupt stop recovery | Codex force-stopped the exact phone-only spike process while connected. The restore marker appeared. On restart, the console printed “Restored the PC speakers”. The owner confirmed PC audio returned. |
| iPhone lock | Owner confirmed audio kept playing while the phone was locked for 10 seconds. |

The PC sent approximately 129 kbps during the real stream. The corrected real-stream client counters, a precise latency measurement, and a 64 kbps comparison were not provided or run. The optional Accessibility pointer test is unrelated and was not performed.

The Audio Session API is feature-detected. The tested page setting is for the throwaway spike only. The permanent Nexus page and companion were not changed for audio. The setting may cause the browser audio session to interrupt or take priority over other phone audio.

After the tests, the audio server stopped, the temporary test page edit was confirmed against the spike branch, and no port 8444 listener or spike process remained. The speaker restore marker was absent. Test URLs and tokens were not added to the repository.
## Questions for the owner

_(empty)_
