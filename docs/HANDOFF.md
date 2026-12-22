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
Status: **ready for Codex** (branch `emergency-hotkey`)

Goal: Windows check of two new things: (1) the emergency-disconnect hotkey **Ctrl+Alt+Shift+D**, and (2) the temporary certificate key cleanup (the key must be deleted when the companion stops, and leftovers deleted at next start). Neither has run on Windows.

Steps for Codex (no admin needed; do not change PATH or firewall):
1. `git fetch origin && git checkout emergency-hotkey && git pull`; `cd companion` then `dotnet test Nexus.Companion.Tests`. Report counts.
2. `cd Nexus.Companion`. Use the existing real config (cert + Tailscale address). Note the files in `%APPDATA%\Microsoft\Crypto\Keys` (names and times) before starting.
3. `dotnet run -- serve`. Expect the line "Emergency disconnect hotkey: Ctrl+Alt+Shift+D". Report whether a key file appeared and whether `%LOCALAPPDATA%\NexusCompanion\cert-key.marker` exists.
4. Hotkey with nobody connected: press Ctrl+Alt+Shift+D (with another window focused). Expect "Emergency hotkey: nobody was connected." If Codex cannot press keys, ask the owner.
5. Owner pairs/signs in from the iPhone test page (`spike-pairing.html?v=2`, `pair` in the console if needed), then presses the hotkey. Expect the phone log `Closed code=1008 reason="Disconnected by the PC"` and a console line. Then confirm the phone can sign in again.
6. `quit`. Expect "Removed the temporary certificate key" in the log, the marker file gone, and the key file from step 3 gone. Report any key file still left.
7. Crash test: start `serve` again, then end the process abruptly (Task Manager or `Stop-Process`, ask the owner first). Confirm a key file and marker remain, then start `serve` again: expect "Removed a certificate key left by an earlier run" and the old key file gone. Quit normally.
8. Check the log has the hotkey events and no secrets. Do not delete anything else.
9. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `emergency-hotkey-results`, and push. Do not merge.

## Previous task (done): pairing phone test on branch `pairing-phone-test`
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

Branch: pairing-phone-results. Only this handoff document changed.

With owner approval, Codex downloaded the new test dependency into the workspace and ran the Windows suite. 31 passed, 0 failed, 0 skipped. The public pairing page returned HTTP 200.

There was no existing real config or backup. Codex created the real config with the Tailscale address, existing certificate, LGPL FFmpeg and libopenh264. The check reported LGPL, encoder available and "All checks passed" (exit 0). No PATH or firewall changes were made.

Codex started the server on the Tailscale address with TLS. It reported listening successfully. No firewall prompt was approved. The owner tested Safari on the iPhone and supplied the page log. Codex observed the PC console.

| Check | Result |
|---|---|
| Wi-Fi pairing | Paired and saved; open time 255 ms. |
| Sign-in | Ready reply; successful opens included 69, 76 and 82 ms. |
| PC list and disconnect | Phone appeared in the list. Safari received clean close 1008 with "Disconnected by the PC". |
| Revoke | PC reported revoked and disconnected the test device. A later sign-in returned Unauthorized and clean close 1008. |
| Wrong code | Four WrongCode replies, then TooManyAttempts. The correct code afterward returned NoActiveCode. |
| Mobile data | New pairing succeeded in 1,079 ms to open; sign-in succeeded in 453 ms to open. |

The page keeps the pairing connection open. Tapping Sign in immediately showed "Already connected"; disconnecting first worked. Two earlier unexpected closes showed code 1006. Their cause was not established.

The log contained pairing, sign-in and revoke events. A pattern scan found no known test pairing codes, secret assignments or unexpected long hex strings after excluding SHA-256 fingerprints. This is not a comprehensive secret audit.

Metadata comparison found one new file under the user's Microsoft Crypto Keys folder after server startup. No private key contents were read or deleted. The timing is consistent with the Windows certificate import, but the file's purpose was not independently verified.

The server quit with exit code 0. No NexusCompanion process or test listener remained. The new real config and log were retained. The final mobile test pairing remains saved; the owner can revoke it from the PC console and clear the phone's saved pairing using the page button.
For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
