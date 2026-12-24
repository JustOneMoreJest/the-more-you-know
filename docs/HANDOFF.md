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
Status: **ready for Codex** (branch `nexus-audio-page`; page `?v=25`; companion unchanged from main)

Goal: first real end-to-end test of PC audio on the iPhone. New: a **Sound** button in the toolbar opens a panel with a source picker, "Play on" checkboxes (PC speakers / This phone, at least one must stay on), a phone volume slider with Reset, and a Listen button. The headless-Chrome check against a fake PC passed; nothing has been tried on the real PC or phone.

Steps (no admin; no firewall changes; the owner holds the phone):
1. Pull the branch, restart the companion normally (startup line should say audio on).
2. Phone: open the page with `?v=25`, connect, tap Sound. Confirm the source list shows the default PC sound plus real devices, tap Listen with both outputs on while the PC plays music: sound on phone, PC still plays. Check the phone's Silent switch on and off.
3. Untick "PC speakers" (phone only): PC goes silent, phone keeps playing, notice appears. Tick it back: PC returns. Try unticking both: it must refuse.
4. Stop listening: PC audio is normal. Listen again then Disconnect: PC audio is normal. With phone only, kill the companion and restart: it should say it restored the speakers.
5. Pick a microphone source if one exists; report whether it works.
6. Report subjective quality, any crackle/dropouts, rough delay versus video (is it noticeably behind?), and whether the phone is locked/backgrounded behavior. Do not change code. Write results below, commit only `docs/HANDOFF.md` to `nexus-audio-page-results`, push, do not merge.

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

Branch: `nexus-audio-page-results`. Only this handoff document changed.

With owner approval, PR #51 was merged and v25 was verified live. The companion ran as a regular user with audio on at 128 kbps.

| Check | Result |
|---|---|
| PC and phone audio together | Owner heard audio from both the iPhone and PC. |
| Phone only | Owner reported PC audio stopped while phone audio continued. A notice was shown. |
| Both outputs off | Owner confirmed the page refused this. Turning PC speakers back on restored PC audio. |
| Stop and disconnect | Owner said PC audio was normal throughout these checks. |
| Abrupt stop recovery | Codex force-stopped the companion during phone-only listening. Restart printed “Restored the PC speakers”. Owner confirmed PC audio had returned after restart. The restore marker was later absent. |
| Microphone source | Not tested. Owner said their microphone is currently broken. Keep the microphone option visible as a future capability. |
| Quality, latency and phone lock | Owner reported no audio complaints. They did not separately report a delay measurement or phone-lock behavior. |
| Silent Mode on/off | Not separately reported in this v25 run. The prior spike test demonstrated playback in Silent Mode with the playback audio session setting. |

NuGet restore used cached packages. It printed NU1900 warnings because the vulnerability metadata service was unreachable. No firewall or configuration changes were made. The original audio setting remained at its default.

The companion was stopped after testing. No code changes were made for this task. The microphone option remains in the v25 UI for later testing when a working microphone is available.
## Questions for the owner

_(empty)_
