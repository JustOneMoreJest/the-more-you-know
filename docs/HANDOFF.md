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
Status: **ready for Codex** (branch `nexus-keyboard`; owner approves the push first)

Goal: first test of **typing from the iPhone**. Page `?v=11`. The Keyboard button opens the phone keyboard; what you type is sent to the PC as text (any characters, via Windows Unicode input), and Backspace/Enter/Tab/Esc/arrows/Delete are sent as keys. While the keyboard is open the toolbar shows Keyboard plus Esc, Tab, arrows and Del. Not built: Ctrl/Alt/Windows combos (copy/paste shortcuts) and function keys. Copilot only unit-tested the message handling on Linux; the Windows keyboard code and the iOS typing events have never run.

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-keyboard && git pull`; `dotnet run -- serve` in `companion\Nexus.Companion`.
2. Owner on iPhone (`?v=11`): tap a text field on the PC (Notepad is ideal), tap Keyboard, type a sentence with capitals, digits and punctuation. Report anything missing, doubled, or wrong.
3. Backspace (also when the phone's own box is empty), Enter (new line), Tab, arrow keys, Del, Esc in Notepad or a browser address bar.
4. Autocorrect/predictive text and dictation: do suggestions cause wrong or doubled text? Try an accented letter (long-press e) and an emoji.
5. Type into a password field or an elevated (admin) window: report what happens (Windows may refuse; that is expected for admin windows).
6. Close the keyboard (Keyboard button, or tap the video): do the other toolbar buttons return and the picture look normal in portrait and landscape?
7. Check the log for secrets (typed text must NOT appear in it), quit, write results below, commit only `docs/HANDOFF.md` to `nexus-keyboard-results`, push, do not merge.

Note for Codex: Actions runs the routine tests on PRs touching `companion/`; focus on the real keyboard and the iPhone.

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

Branch: nexus-feel-fixes-results. Only the handoff document changed on this results branch. The owner approved publishing the page-only PR #31, which was merged. Companion code and the results branch were left unmerged.

The public v9 page was verified live. Codex started the Windows companion with remote input on. The owner tested the iPhone page; the PC logged sign-in, video start and remote input. Routine tests were left to Actions.

| Check | Result |
|---|---|
| Scroll | The owner reported the fixes worked, including one-finger Scroll and returning to pointer movement. Scroll direction was not separately described. |
| Local priority | The owner reported it worked. The 1.5-second handoff was not independently timed. |
| Keyboard | The owner preferred a different layout. While the keyboard is open, hide or replace the other toolbar buttons and let the keyboard use the space it needs. Restore the buttons when it closes and keep the video picture visible throughout. Portrait and landscape details were not separately reported. |

The companion quit. No companion, test ffmpeg process, listener or certificate marker remained. A limited log scan found no matching secret patterns in this run. Five code-shaped matches in the existing log were older encoder entries. This is not a comprehensive secret audit.
## Questions for the owner

_(empty)_
