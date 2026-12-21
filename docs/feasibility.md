# Feasibility: GitHub Pages ⇄ Tailscale ⇄ Windows HTTPS/WSS

Status levels: **Planned / In development / Implemented / Tested / Verified**.
"Tested" = run by the agent in a dev sandbox. "Verified" = run by the owner on real devices.

The spike code is **temporary** and isolated: `companion/spike/` and `tools/nexus/spike.html`
(not linked from the site). It is not part of the permanent Nexus architecture until reviewed.

## Question
Can an HTTPS page on GitHub Pages (`https://justonemorejest.github.io`) open a `wss://` connection
to a Windows app reachable only over Tailscale, from iPhone Safari on mobile data?

## Spike design
- ASP.NET Core (net8.0, unelevated) listens on the **Tailscale IP only** with a `tailscale cert` certificate.
- `/ws` accepts a WebSocket only if the `Origin` is the Pages origin **and** a per-run random token matches.
- Messages: text → echoed back (round-trip time shown); `stream:start` → ~10 fps generated BMP frames.
- No input, capture, or persistent credentials. No secrets in the repo; the token is printed on the PC at startup.

## Results so far

| Check | Status | Notes |
|---|---|---|
| Spike builds (.NET SDK 11, targeting net8.0) | Tested (Linux sandbox) | |
| WSS with a self-signed cert: echo + 12 frames in ~1.2 s, valid BMP | Tested (Linux sandbox) | Node client, not a browser |
| Wrong `Origin` rejected (403) | Tested (Linux sandbox) | |
| Wrong token rejected (403) | Tested (Linux sandbox) | |
| Pages enabled from `main` `/`, HTTPS enforced | Verified via GitHub API | Legacy build type |
| Tailscale cert for `*.ts.net` is issued by Let's Encrypt | Documented by Tailscale, **not yet tested** | Requires MagicDNS + HTTPS enabled |
| Windows companion runs on owner's PC | Verified (owner-reported, via Codex) | Build and PC self-tests passed; no firewall changes needed |
| Safari (Wi-Fi) → spike | Verified (owner-reported) | |
| Safari (mobile data) → spike | Verified (owner-reported) | Primary question: yes, it works |
| Echo round trip | Verified (owner-reported) | 14 ms |
| Image stream | Verified (owner-reported) | 9.0–9.4 fps against a ~10 fps target |
| Drop and reconnect | Verified (owner-reported) | Reconnect succeeded after interruptions; one abnormal close (code 1006), likely during network/VPN switching |
| VPN coexistence on iPhone | Not separately verified | Only Tailscale was in use as far as reported |

Figures are as reported by the owner; raw logs were not attached.

## Conclusion
The GitHub Pages (HTTPS) → Tailscale → Windows WSS approach is **feasible** on iPhone Safari over Wi-Fi and
mobile data, using a `tailscale cert` certificate. This does not yet validate real desktop capture,
encoding, input, or authentication design.

## Issues found on Windows (fixed locally by Codex, not yet in the repo)
1. Windows TLS (SChannel) rejected a certificate loaded with an ephemeral private key.
   `X509Certificate2.CreateFromPemFile` needs the key to be persisted/exported (e.g. re-import from PFX bytes)
   for Kestrel on Windows. The Linux sandbox did not reveal this.
2. The server did not reply to WebSocket close frames, producing unclean closes.
   It must complete the close handshake.

The fixes are on branch `spike-windows-fixes` (commit `ec80a36`), pushed but **not merged**.

Review (code read plus a Linux build, exit code 0, 0 warnings): the changes are small and match the descriptions.
The Windows runtime behaviour was tested by the owner/Codex, not by this review.
- The cert is re-imported from a PKCS#12 export on Windows only. On Windows the default import flags may persist
  the private key in the user's key store (`%APPDATA%\Microsoft\Crypto`). This is acceptable for the spike, but
  the permanent companion must choose key storage deliberately (e.g. DPAPI, with a cleanup step).
- The close handshake is now completed with `CloseOutputAsync`.
- Not yet explained: one abnormal close (1006), likely during network/VPN switching. Mobile-data metrics were
  not recorded separately.

## Desktop capture baseline (`companion/capture-spike`, JPEG over WSS)

Run by Codex on the owner's Windows PC with the owner's iPhone Safari. Figures are owner/Codex-reported
(details in `docs/HANDOFF.md`). The spike is view-only and temporary.

| Setting (width / quality / target fps) | Network | Phone fps | KB/frame | PC capture + encode |
|---|---|---|---|---|
| 1280 / 60 / 10 | Wi-Fi | 9.2-9.4 | 72 | ~36 ms |
| 1280 / 60 / 10 | Mobile data | 7.8 | 72 | ~36 ms |
| 960 / 50 / 15 | Wi-Fi | 12.9 | 42-52 | 35-40 ms |
| 1920 / 70 / 10 | Wi-Fi | 9.2-9.4 | 165-219 | 30-32 ms |

Approximate bandwidth: about 3 Mbps (960), 5 Mbps (1280), 12-15 Mbps (1920) at ~9 fps.

Findings:
- Full-frame JPEG over WSS is a workable baseline: low added delay (owner watched YouTube side by side with the
  monitor and judged the delay small and acceptable). It is bandwidth-heavy, so 1920 is impractical on mobile data.
- Achieved fps sits a little below target (about 9.3 of 10). Not yet investigated.
- Server CPU was low (peak 1.4%, average 0.3% over 90 s across 16 logical CPUs), but the sample included idle time.
- The one-viewer limit works (HTTP 409 for a second connection).

Not verified: cause of several code 1006 failures on mobile data before a successful retry; text readability on the
phone; cursor capture (GDI does not capture it); protected or hardware-overlay content; a clean application exit code
after Ctrl+C; CPU use during sustained streaming.

Next candidates: H.264 over WebSocket with WebCodecs, and WebRTC with a permissively licensed library.

## H.264 over WebSocket + WebCodecs (`companion/h264-spike`)

ffmpeg (`gdigrab` capture, `libx264`) encodes H.264; the companion forwards access units over WSS; iPhone Safari
decodes with WebCodecs `VideoDecoder`. Run by Codex on the owner's Windows PC and iPhone; figures are
owner/Codex-reported (details in `docs/HANDOFF.md`). View-only and temporary.

| Encoder / width / target kbps | Network | Safari fps | Safari kbps | Dropped |
|---|---|---|---|---|
| libx264 / 1280 / 2500 | Wi-Fi | 15.0-15.2 | 2091-2281 | 0 |
| libx264 / 1280 / 2500 | Mobile data | 15.1-15.5 | 2319-2390 | 0 |
| libx264 / 960 / 1500 | Wi-Fi | 15.0-15.3 | 1271-1400 | 0 |
| libx264 / 1920 / 5000 | Wi-Fi | 15.0-15.4 | 4695-4760 | 0 |
| h264_mf / 1280 / 2500 | Wi-Fi | 15.0-15.2 | 938-1515 | 0 |

Findings:
- Zero decode errors in Safari. The cursor is captured. Delay was small and acceptable (not timed).
- Compared with the JPEG baseline (about 9 fps at 5 Mbps for 1280, 12-15 Mbps for 1920), H.264 gives 15 fps at about
  2.3 Mbps (1280) and 4.7 Mbps (1920), with a sharper picture at 1920.
- The Windows built-in encoder (`h264_mf`) looked clearly worse for delay and quality to the owner.
- CPU: ffmpeg averaged 2.5% (peak 3.7%) and the server 0.2% across 16 logical CPUs at 1920 width (9 active samples).
- No leftover ffmpeg process after Disconnect or Ctrl+C.
- Codex checked the ffmpeg ZIP against the publisher's SHA-256 and a Defender scan found no detections. That is not proof of safety.

Recommendation (pending owner review): use WebSocket + H.264 + WebCodecs as the first streaming method.
Defer WebRTC. It is only worth revisiting if poor networks expose TCP head-of-line blocking.

Not verified: true end-to-end latency, behaviour on poor or switching networks, long sessions, clean exit code after
Ctrl+C, hardware encoders (NVENC / QuickSync / AMF), UAC and lock-screen limits.

Open licensing issue: `libx264` comes from a GPL ffmpeg build. Fine for measurement, but it must be resolved before
anything is distributed (e.g. hardware encoders via an LGPL build, or user-installed ffmpeg).

## Known limitations / risks
- The BMP stream is for connectivity only; it says nothing about real desktop-capture performance.
- Browsers hide WebSocket error details, so failures need diagnosing from the PC log and the on-page log.
- Safari treats `wss://` to a `*.ts.net` name as ordinary HTTPS. It should be fine with a real certificate,
  but this is unconfirmed on iOS.
- A Windows Firewall prompt may appear for `dotnet.exe`. Allow only the network profile Tailscale uses.
- The spike is not an authentication design. The token only protects the test.

## WebRTC library evaluation (not yet decided; WebSocket remains the fallback)

| Option | Language | Licence | Activity | Notes |
|---|---|---|---|---|
| SIPSorcery | C# | BSD-3 **plus** an additional geographic use restriction | Active | **Not selected** pending owner decision |
| MixedReality-WebRTC | C# | MIT | Archived 2022 | Rejected |
| Pion (`pion/webrtc`) | Go | MIT | Very active | Mature. Companion would be Go, not C#. |
| webrtc-rs | Rust | Apache-2.0 | Active | Younger; Rust companion |
| aiortc | Python | BSD-3 | Active | Packaging/perf poor for desktop capture |

Open questions before choosing:
- Can a C# companion drive a Pion or webrtc-rs sidecar process? That adds complexity.
- Is H.264 hardware encode reachable from the chosen stack?
- Is a plain WebSocket + WebCodecs (H.264 over WSS) good enough? It would avoid WebRTC entirely.
  The spike can be extended to measure this.

I have only checked licence and activity from GitHub metadata. I have not tested any of these for streaming.

## Owner checklist (manual steps)

### 1. Check Windows and .NET
Open **PowerShell** (no admin needed) and run:
```powershell
winver                 # opens a dialog: note the Windows version/build
dotnet --list-sdks     # lists installed SDKs
```
If `dotnet` is not found, install the **.NET 8 SDK** (free) from https://dotnet.microsoft.com/download/dotnet/8.0.
Any SDK 8 or newer works. Send me the Windows version and the SDK list.

### 2. Tailscale network
1. Install Tailscale on the PC (https://tailscale.com/download) and sign in. The free Personal plan is enough.
2. Install **Tailscale** from the App Store on the iPhone and sign in with the same account.
   Note: iOS allows only one VPN active at a time. If you use another VPN, turn it off for this test.
3. Open https://login.tailscale.com/admin/dns:
   - Confirm **MagicDNS** is enabled.
   - Under **HTTPS Certificates**, click **Enable HTTPS** (acknowledge that your machine names appear in public certificate logs).
4. On the PC, in PowerShell: `tailscale status` shows both devices. Note the PC's full name
   (`pcname.tailXXXX.ts.net`) and its IP (`tailscale ip -4`).

### 3. Get the certificate (PC)
```powershell
mkdir $HOME\nexus-spike ; cd $HOME\nexus-spike
tailscale cert --cert-file pc.crt --key-file pc.key pcname.tailXXXX.ts.net
```
Keep `pc.key` **private**. Never commit it. It must not be put in the repo.

### 4. Run the spike (PC)
```powershell
cd <repo>\companion\spike
dotnet run -- --cert $HOME\nexus-spike\pc.crt --key $HOME\nexus-spike\pc.key --bind <tailscale-ip> --port 8443
```
Note the printed **Session token**. Allow the Windows Firewall prompt on the Private network only, if asked.
If the prompt doesn't appear and the phone can't connect, tell me. I'll give you a scoped firewall rule.

### 5. Test from the iPhone
1. Confirm Tailscale is connected on the phone.
2. Open `https://justonemorejest.github.io/the-more-you-know/tools/nexus/spike.html`.
   This only works after the spike page is merged to `main`. Until then, tell me and we'll handle it.
3. Enter `pcname.tailXXXX.ts.net:8443` and the token. Tap **Connect**, **Send echo test**, **Start image stream**.
4. Repeat with Wi-Fi turned off (mobile data), then turn Tailscale off and on, and use Connect again to test recovery.
5. Report: connected or not, the echo round-trip time, the fps shown, and any log errors.
   Also note the on-screen log text and the PC console output.
