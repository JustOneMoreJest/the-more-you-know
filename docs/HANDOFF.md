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
Status: **ready for Codex** (branch `capture-spike`)

Goal: measure real desktop capture over the already-proven WSS path. View-only: no input is accepted.
Program: `companion/capture-spike` (net8.0-windows, GDI `CopyFromScreen` + JPEG; uses `System.Drawing.Common`).
Page: `tools/nexus/spike.html` (now shows KB/frame and decodes JPEG).
Copilot only built this on Linux (build exit 0). It has **never run on Windows**, so expect possible bugs.

Steps for Codex (no admin needed):
1. `git fetch origin && git checkout capture-spike && git pull`
2. `cd companion/capture-spike && dotnet build`. Report the result and any errors.
3. Reuse the cert in `$HOME\nexus-spike` (renew with `tailscale cert` if expired). Run:
   `dotnet run -- --cert $HOME\nexus-spike\pc.crt --key $HOME\nexus-spike\pc.key --bind <tailscale-ip> --port 8443`
   (defaults: max-width 1280, quality 60, 10 fps). Show the owner the session token. Stop the older spike first if it is running.
4. Self-test before the phone: confirm the server prints the listening line and that it exits cleanly on Ctrl+C.
5. **Page hosting:** the updated `spike.html` is only on Pages after the owner merges this branch into `main`.
   Ask the owner to approve that merge (it is a test page and a test program only), or the old page will show a broken image for JPEG.
6. Owner tests on iPhone (Tailscale on): open the spike page, connect, tap "Start image stream".
   Try Wi-Fi and mobile data. Record fps, KB/frame, how it looks (readable text?), and visible lag.
7. Also try these runs and record the server console lines (`avg capture+encode`, `avg size`, `send rate`) for each:
   - `--max-width 1280 --quality 60 --fps 10` (default)
   - `--max-width 960 --quality 50 --fps 15`
   - `--max-width 1920 --quality 70 --fps 10`
8. Note: the mouse cursor is **not** captured by this method. Note CPU usage in Task Manager while streaming.
9. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to `capture-spike`, and push. Do not merge.

Known limits of this spike: GDI capture misses the cursor and some protected or hardware-overlay video.
It cannot see UAC prompts or the lock screen, since the program is unelevated. This is expected.

## Results from Codex

Branch: `capture-results`, based on `d6d1efe` (PR #4 merged). This update changes only this handoff document.

Codex built `companion/capture-spike` on Windows with .NET SDK 8.0.428. Build passed with 0 warnings and 0 errors. The existing Tailscale certificate was valid. The server listened on the PC's Tailscale address without administrator access or firewall changes. The published page contained JPEG support.

The owner tested iPhone Safari. The following figures are from the phone log supplied by the owner and the PC console observed by Codex. Sizes are cumulative averages and varied with desktop content.

| Settings (width / quality / target FPS) | Phone | PC capture + encode | PC send rate / size |
|---|---|---|---|
| 1280 / 60 / 10, Wi-Fi | 9.2–9.4 FPS, 72 KB/frame | 36 ms | 9.1–9.3 FPS, 72 KB |
| 1280 / 60 / 10, mobile data | Connected after retry; 7.8 FPS at 250 frames, 72 KB/frame | 36 ms | 7.7 FPS at 250 frames, 72 KB |
| 960 / 50 / 15, Wi-Fi | 12.9 FPS, 42–52 KB/frame | 35–40 ms | 12.8–12.9 FPS, 42–52 KB |
| 1920 / 70 / 10, Wi-Fi | 9.2–9.4 FPS, 165–219 KB/frame | 30–32 ms | 9.2–9.3 FPS, 164–219 KB |

The owner switched off Wi-Fi during the first stream. Several mobile connection attempts failed with code 1006 before a successful retry. Codex reproduced HTTP 409 when a second connection was attempted while another was open. A lingering connection may explain the retries, but the original failure cause was not confirmed.

The owner forgot Task Manager. Codex sampled the server process for 90 seconds during the first test period. Peak was 1.4% and the overall average was 0.3% normalized across 16 logical CPUs. The interval included idle time, so the average is not streaming-only.

The owner played a YouTube video and compared the phone image side by side with the monitor. They noticed a very small delay and found it acceptable. Text was quite small; readability was not closely inspected and no preferred setting was reported. Cursor visibility and protected/overlay content were not separately tested. The server was stopped with Ctrl+C and the listener was gone. The command wrapper returned exit code 1, so a clean application exit code was not verified. No code changes were made.

For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
