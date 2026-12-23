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
Status: **ready for Codex** (branch `nexus-touch-input`; owner approves the push first)

Goal: first test of **mouse control** from the iPhone. The Nexus page (`?v=7`) now has a "Mouse" button (on by default). Trackpad style: one-finger drag moves the PC pointer, tap = left click, two-finger tap = right click, two-finger drag = scroll, tap then touch-and-drag = hold the left button (drag/select). With Mouse off, a finger pans the zoomed view. The companion has a new `AllowInput` setting (default true) and uses Windows SendInput/SetCursorPos. Copilot only tested the message handling on Linux with a fake mouse; the Windows code and the gestures have never run.

Steps for Codex (no admin needed; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-touch-input && git pull`. `dotnet run -- serve` in `companion\Nexus.Companion`. The startup line should say `remote input on`.
2. Owner, on the iPhone: open the page with `?v=7`, Connect. Try each gesture and report what the PC did: move (does the pointer follow the finger, is it too fast or too slow, does it reach all four corners and any second monitor), tap click, two-finger tap right-click menu, scroll in a browser (direction right?), tap-then-drag to select text or move a window, double-click an icon.
3. Does the pointer land where the picture shows it? Report any offset, especially with Windows display scaling above 100%.
4. Press Ctrl+Alt+Shift+D mid-drag: is any mouse button left stuck down afterwards? Also lock the phone mid-drag.
5. Turn Mouse off: does a finger pan the zoomed view again?
6. Set `"AllowInput": false` in config.json, restart: does the phone still see video, and does the Mouse button disable itself on first touch? (Restore the setting after.)
7. Does physically using the PC mouse at the same time fight with the phone? (Known gap: no local-priority yet.)
8. Check the log for secrets, quit the companion, write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to `nexus-touch-input-results`, push, do not merge.

Note for Codex: Actions already runs the routine tests on a Windows runner for PRs touching `companion/`. Focus on what it cannot do: the real mouse, Windows scaling, the iPhone.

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

Branch: nexus-touch-input-results. Only the handoff document changed on this results branch. The owner approved publication of page-only PR #29 and the remote mouse test. PR #29 was merged; companion code and this results branch were not merged.

The owner tested the real iPhone page against the Windows companion. Codex observed the companion logs. Routine tests were skipped as requested.

| Check | Result |
|---|---|
| Pointer | The owner found speed and feel excellent. The pointer reached all corners and clicks appeared aligned. No second monitor was available. Windows scaling was not independently measured. |
| Clicks and selection | The owner reported clicks worked and double-tapping opened an empty desktop folder. Text selection felt finicky. |
| Scroll | Two-finger scrolling worked. The owner would prefer one-finger scrolling. Scroll direction was not separately reported. |
| Interrupted drag | The owner reported selection stopped both when the emergency shortcut was pressed mid-drag and when the phone was locked mid-drag. The PC logged the emergency disconnect. The physical button state was not measured independently. |
| Mouse off | The owner confirmed one-finger swiping panned the zoomed view. |
| Input disabled | With AllowInput false, video still played and the Mouse button greyed out on touch. The original settings were restored byte-for-byte. |
| Re-enable | After restarting with input on, the existing page kept Mouse disabled. Reloading the page allowed the owner to continue. The current page does not reset the disabled button on reconnect. |
| Local and remote mouse | The owner felt the mice fought each other, with the physical mouse having more control. Fast local movement made remote steering difficult. This is not a reliable access-control safeguard. |

The owner also reported that the phone keyboard sometimes stayed on screen after a button tap. The current keyboard button only focuses a placeholder input. Keyboard transmission was not part of this mouse test.

The server quit and no companion, test ffmpeg process, listener, backup or certificate marker remained. A limited log scan found no secret assignments, private-key blocks or long hex values. Five code-shaped matches were older encoder log entries from December 22, with none from this run. This is not a comprehensive secret audit. The test phone remains paired.
## Questions for the owner

_(empty)_
