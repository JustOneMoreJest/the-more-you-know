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
_(empty)_

For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
