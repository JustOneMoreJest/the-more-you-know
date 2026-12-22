# Pairing and trusted devices

Status: **core logic and the PC-side `serve` command implemented and unit-tested on Linux (loopback, plain WebSocket).** Not tested on Windows, over TLS/Tailscale, or from a phone. The Nexus web page does not use it yet.

## Owner decisions
- Pairing codes last **5 minutes** and work once.
- A paired phone stays trusted **until the owner revokes it**.

## Design
1. Pairing is started **on the PC only**; the website cannot start it. The PC shows an 8-digit code (`1234-5678`).
2. The phone sends the code plus a device name. On success the PC creates a random 256-bit **device secret**, returns it once, and stores only its SHA-256 fingerprint in `devices.json`.
3. Later connections present the secret. Revoked or unknown secrets are rejected. All stored devices are compared in constant time.
4. Wrong guesses count against the active code. After **5 wrong guesses** the code is cancelled and a new one must be started on the PC. Starting a new code cancels the old one.
5. Device names are stripped of control characters and limited to 40 characters.
6. `devices.json` is written atomically (temp file then replace).

## Server (`NexusCompanion serve`)
- Endpoint `/ws`. Origin must be on `AllowedOrigins`. The first message (max 2 KB, 10 s timeout) is either
  `{"type":"pair","code":"1234-5678","name":"My iPhone"}` or `{"type":"auth","secret":"..."}`. Anything else closes the connection.
  Secrets travel in the message, not the URL, so they do not appear in URLs or logs.
- One phone at a time (second gets HTTP 409). After sign-in the connection only idles: no video and no input exist yet.
- Console commands: `pair` (shows a code on screen only, never logged), `list`, `revoke <id>` (also drops that phone if connected),
  `disconnect` (emergency disconnect of whoever is connected), `quit`.
- Binding rules from the config apply (Tailscale/loopback only by default; certificate required unless loopback).
- Disconnects send a proper WebSocket close ("Disconnected by the PC").

## Phone test results (Codex + owner, Windows, Tailscale TLS, iPhone Safari)
Pair, sign in, disconnect, revoke and the wrong-code limit (4 x WrongCode, then TooManyAttempts, then NoActiveCode) all behaved as designed.
Open times: ~255 ms pairing and ~70-80 ms sign-in on Wi-Fi; ~1.1 s pairing and ~450 ms sign-in on mobile data. 31 tests pass on Windows.
Log scan found no codes or secrets (pattern check only). A new file appeared in the user's Crypto Keys folder after startup (purpose not verified).
Two unexplained close code 1006 events were seen. The test page keeps the pairing connection open, so "Sign in" right after pairing says "Already connected".

## Not done yet (planned)
- Nexus page sign-in UI (the temporary `spike-pairing.html` is the only phone client).
- Panic Lock and a tray button (the console `disconnect` and the Ctrl+Alt+Shift+D hotkey exist and work on Windows; the hotkey only disconnects, the phone can sign in again).
- Logging is basic: pair/sign-in/fail/revoke/disconnect events are logged; no alerting.
- Windows certificate key cleanup is written (owner decision: remove on stop, clean leftovers at next start) and tested on Windows (key gone after quit; crash leftover removed at next start; Codex-reported). The key's name is saved in `cert-key.marker`, deleted on quit, and deleted at next start after a crash.
- Binding the device secret to the browser (it is a bearer secret), per-device permissions, and where the iPhone stores the secret
  (the Pages site must stay free of third-party scripts).
- Rate limiting of sign-in attempts per address (secrets are 256-bit so guessing is not feasible; pairing is limited per code).

## Known limits
- A bearer secret is exposed if the phone's browser storage is compromised. Revoke on loss.
- File permissions on `devices.json` rely on the default per-user `%LOCALAPPDATA%` folder.
- While a phone is connected or mid-sign-in, other phones get 409 (a stuck unauthenticated connection blocks for up to 10 s).
