# Pairing and trusted devices

Status: **core logic implemented and unit-tested (Linux). No network access to it yet.** Not tested on Windows or a phone.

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

## Not done yet (planned)
- `pair`, `devices`, `revoke` commands and the server endpoints that use this logic.
- Logging of pair/connect/revoke events (the logger already masks secrets).
- Binding the device secret to the browser (it is currently a bearer secret; the phone must keep it private, and the connection is WSS-only over Tailscale).
- Per-device permissions (e.g. view-only), device expiry (not wanted for now), Panic Lock.
- Where the iPhone stores the secret (browser storage is readable by any script on that origin; the Pages site must stay free of third-party scripts).

## Known limits
- A bearer secret is exposed if the phone's browser storage is compromised. Revoke on loss.
- File permissions on `devices.json` rely on the default per-user `%LOCALAPPDATA%` folder.
