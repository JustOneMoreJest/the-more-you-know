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
Status: **ready for Codex** (branch `nexus-shortcuts`; owner approves the push first)

Goal: test **keyboard shortcuts** and the **compact keyboard layout**. Page `?v=13`.
- New buttons while the keyboard is open: Copy, Paste, Cut, All, Undo (Ctrl+C/V/X/A/Z), and one-shot Ctrl, Alt, Shift (tap, then the next key you type or tap, e.g. Ctrl then phone key "f"; Shift then an arrow selects). Windows key and function keys are deliberately not included (Win+L would lock the PC).
- Layout: with the keyboard open in portrait, the title bar and "Hide controls" are hidden and all keys sit in one sideways-scrolling row, so the picture stays larger. Landscape keeps the side rail.
- Also re-test the Esc/Tab/arrow/Del buttons, which did nothing last time (fix in v12).

Steps (no admin; no PATH or firewall changes):
1. `git fetch origin && git checkout nexus-shortcuts && git pull`; `dotnet run -- serve` in `companion\Nexus.Companion`.
2. Owner on iPhone (`?v=13`): in Notepad type a sentence, tap All, Copy, click at the end, Paste; then Cut, Undo. Report each.
3. Ctrl button then type `a` on the phone keyboard (select all); Shift then an arrow (select); Alt then Tab is allowed to behave however Windows does, report it.
4. Esc, Tab, arrows, Del buttons: do they work now and does the keyboard stay open?
5. Is any modifier ever left stuck on the PC afterwards (type normally, check capitals/shortcuts behave normally)? Does a lit modifier button clear when the keyboard closes?
6. Layout: in portrait with the keyboard open, how big is the picture, can you scroll the key row, is everything tappable? Same in landscape; after closing, does the normal toolbar and title bar return?
7. Check the log for secrets (typed text must not appear), quit, write results below, commit only `docs/HANDOFF.md` to `nexus-shortcuts-results`, push, do not merge.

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

Branch: nexus-shortcuts-results. Only this handoff document changed on the results branch. The owner approved page-only PR #35, which was merged. Companion code and the results branch were not merged.

The public v13 page was verified live. Codex started the Windows companion with remote input on. The owner tested iPhone Safari against blank Notepad. Routine tests were left to Actions.

| Check | Result |
|---|---|
| All and Copy | The owner saw the dummy sentence highlighted. Codex verified the clipboard matched the known dummy sentence without displaying its contents. |
| Paste, Cut, Undo | The owner reported all three worked. |
| Ctrl+A | The owner reported selection worked. |
| Shift+arrow | The owner saw the final digit selected. |
| Alt+Tab | The owner saw the tab lose focus. Switching between the intended Windows windows was not confirmed. |
| Esc, Tab, arrows, Del | The owner reported all worked and the phone keyboard stayed open. |
| Modifier release | The owner reported no stuck modifiers or problems typing normally afterward. |
| Rotated layout | The owner reported a severe failure after rotation. The keyboard occupied about 90% of the screen, leaving Hide controls and a slim picture. Key-row scrolling and tapping in that state were not confirmed. |

The landscape CSS retains the side rail and title bar when the keyboard is open. This may contribute to the small picture, but the cause was not independently confirmed on iOS.

The companion quit. No companion, test ffmpeg process, listener or certificate marker remained. A limited scan found no known test sentence or common secret patterns in the current run's log. This is not a comprehensive audit. The test changed the Windows clipboard to dummy text; its previous contents were not read or restored.
## Questions for the owner

_(empty)_
