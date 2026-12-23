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
Status: **ready for Codex** (branch `sideways-test-2`; docs only, the code is already on `main` and live at `?v=16`)

Goal: decide whether typing with the phone sideways is now mechanically sound, or needs adjustments or an alternative. Changes in `?v=16`: with the keyboard open in landscape the picture is 2x the width-fit and follows the PC pointer; the key row is slimmer and floats over the bottom; touching the picture keeps the keyboard open (so the pointer can be moved); close the keyboard with the Keyboard button.

Steps (no companion changes; no admin):
1. `git fetch origin && git checkout sideways-test-2 && git pull`; `dotnet run -- serve` in `companion\Nexus.Companion`.
2. Owner on iPhone (`?v=16`, confirm it reloaded), sideways, Notepad open with some text. Tap Keyboard. Ask the owner and record plain answers: is the text readable at this size? Can you see what you type while typing? How many lines of Notepad are visible?
3. With the keyboard still open, drag one finger on the picture: does the keyboard stay open and does the pointer move? Tap a line of text lower in Notepad: does it click there and does the view follow?
4. Tap Copy/Paste/arrow buttons from the key row: all reachable and not hidden behind the keyboard or covered? Can the key row be scrolled sideways to reach Del and Undo?
5. Close with the Keyboard button: Fit and the normal layout return? Reopen and close three times in a row: any drift in layout or zoom?
6. Rank the options for the owner, from what was observed: (a) keep this, (b) type with the keyboard only while portrait, (c) a small on-page text line above the keyboard that shows what is being typed, (d) anything else the owner suggests. State clearly which one the owner prefers.
7. If a fix is clearly needed, describe it exactly (what, where, rough size); do not change code. Check the log for secrets, quit, write results below, commit only `docs/HANDOFF.md` to `sideways-test-2-results`, push, do not merge.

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

Branch: sideways-test-2-results. Only this handoff document changed. No code changes or merges were made.

The public v16 page was verified live. Codex started the existing Windows companion with remote input on. The owner tested iPhone Safari and reported that everything functioned, but the layout still did not feel right.

| Check | Result |
|---|---|
| Landscape typing | The owner reported the controls and typing functioned. Exact readable line count and ability to see each character while typing were not separately described. |
| Touch and follow | The owner reported everything functioned. Individual drag, lower-line click and follow behavior were not separately described. |
| Key row | The owner reported no functional issue. Copy/Paste, individual arrows, and scrolling to Del/Undo were not separately confirmed. No clipboard contents were read during this run. |
| Close and reopen | The owner reported no functional issue. Three-cycle layout and zoom drift were not separately measured. |
| Overall | The layout still felt visually wrong to the owner despite functioning controls. |

### Options

The owner suggested replacing the iPhone keyboard with an on-page keyboard resembling a PC keyboard. This is their proposed direction, expressed as a possibility. A final preference was not explicitly confirmed.

Suggested order for exploration from the observed feedback

1. D: Try an on-page PC-style keyboard. It could avoid the system keyboard taking over the screen. The layout and input behavior would need testing.
2. B: Use the native keyboard in portrait as a temporary fallback.
3. C: Add a small typing preview. It could help confirm input but would still consume space.
4. A: Keep the current landscape layout. The owner remains dissatisfied with it.

The current landscape layout is not yet satisfactory. A custom keyboard would need a compact arrangement that preserves enough room for the picture, including access to modifiers and editing keys. This is a design proposal, not a tested fix.

The companion quit. No companion, test ffmpeg process, listener or certificate marker remained. A limited scan found no common secret patterns in this run's log. This is not a comprehensive audit.
## Questions for the owner

_(empty)_
