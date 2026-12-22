# Encoder licensing decision (Nexus video)

Status: **proposed; hardware probe done (see Results). Awaiting owner approval and a live-streaming test.** Not legal advice.

## The problem
The H.264 spike measured well using `libx264` from a **GPL** ffmpeg build. GPL is a strong licence: if The More You Know *distributed* that build
(or software linked to it), the distribution would need to follow GPL terms, including offering source. `libx264` also cannot appear in an
LGPL ffmpeg build. Separately, H.264 itself is covered by patents; this project is a free personal tool and does not distribute encoders itself
unless we choose to, so we keep that risk low by not bundling an encoder.

## Options
| Option | Licence effect | Quality / performance | Notes |
|---|---|---|---|
| A. User installs ffmpeg themselves; companion only launches it as a separate program | We distribute no ffmpeg code; the companion stays under our own licence | libx264 works (best measured) | Extra setup step. Companion must find ffmpeg and check it. |
| B. Ship or require an **LGPL** ffmpeg build with hardware encoders (NVENC, Intel QSV, AMD AMF) | LGPL is compatible with using it as a separate program; if we redistribute it, we must follow LGPL (notices, source offer/link) | Hardware encoders are fast; quality depends on GPU | BtbN publishes `lgpl` variants that omit `libx264`/`libx265`. Needs a GPU with H.264 encode. |
| C. `libopenh264` (Cisco, BSD) | Permissive; Cisco covers patent royalties only for binaries it distributes | Baseline only, lower efficiency | Possible fallback. Not yet tested. |
| D. Windows built-in `h264_mf` | No extra licence | Owner judged clearly worse | Last resort. |

## Recommendation
- **Default: B (LGPL ffmpeg + hardware encoder), with A as an advanced option** for users who install their own ffmpeg with libx264.
- The companion should never bundle a GPL ffmpeg. It should locate ffmpeg from a path the user sets, print which encoder it is using, and refuse to run an unknown binary without confirmation.
- ffmpeg arguments stay built only by the companion from fixed options (no arguments from the network).

## Verified vs. not verified
- Verified (BtbN README): `lgpl` variant exists and lacks libx264/libx265.
- **Not yet verified:** which hardware encoders the owner's PC supports and how they look. See the Codex probe in `docs/HANDOFF.md`.
- Not verified: exact LGPL obligations if we later redistribute ffmpeg. We would re-check before any release.

## Results of the hardware probe (Codex-reported, owner-viewed)
PC: NVIDIA GeForce RTX 5060, AMD Ryzen 7 5700 (no Intel graphics). Build: BtbN win64 LGPL (`--disable-libx264 --disable-libx265`, no `--enable-gpl`/`--enable-nonfree`);
the ZIP matched the published SHA-256; Defender found nothing (not proof of safety; the exe is unsigned). 10 s desktop capture, 1280 wide, 15 fps, 2500k, `-bf 0`:

| Encoder | Result | File size |
|---|---|---|
| `h264_nvenc` | works | 2.0 MB |
| `libopenh264` | works | 0.8 MB (undershoots the target bitrate) |
| `h264_mf` | works | 2.4 MB |
| `h264_qsv` | failed (no Intel GPU) | - |
| `h264_amf` | failed (no AMD GPU) | - |

- NVENC works on this PC with the LGPL build, which supports the recommendation (B). The owner could not tell the quality apart from the earlier stream by eye.
- **Not tested:** live streaming with the LGPL build, latency, NVENC output decoding in iPhone WebCodecs (profile/SPS differs from libx264's Constrained Baseline), other people's GPUs.
- Consequence: hardware encoders depend on the user's GPU, so a software fallback is still needed for PCs without a supported GPU. `libopenh264` is the LGPL-safe candidate.

## Proposed next step
Teach the H.264 spike to use `h264_nvenc` (and `libopenh264`) with the LGPL build, then run the same phone test. Nothing else changes.

## Live phone test of the LGPL-safe encoders (Codex-reported, owner-viewed)
1280 wide, 15 fps, 2500 kbps target, iPhone Safari (Wi-Fi and mobile data), LGPL ffmpeg:

| Encoder | Phone decoded fps / kbps | Phone errors | PC dropped | ffmpeg CPU (avg) |
|---|---|---|---|---|
| libx264 (GPL, earlier) | 15 / 2.1-2.4 Mbps | 0 | 0 | ~2.5% |
| `h264_nvenc` | 11.8-14.6 / 2.0-2.4 Mbps | 1 decoder failure at connect, then recovered | 0 | ~1.4% (+ ~1% GPU video encode, one sample) |
| `libopenh264` | 15.0-15.2 / 0.8-1.2 Mbps | 0 | 0 | ~2.0% |

- **NVENC works but is not clean:** it uses High profile (`avc1.64001f`). Safari reported "Decoder failure" once at the start of each connection, reconfigured, then continued. The cause is unconfirmed (possibly waiting for the first keyframe/headers). Decoded fps dipped below 15. Owner: "nice", small chat text slightly blurry, delay better than before but not as low as an earlier comparison.
- **OpenH264 works cleanly:** Constrained Baseline, 15 fps, no errors, and the owner found it very similar to the others. It used only about 1 Mbps because it undershoots the bitrate target (ffmpeg warned rate control and frame skipping interact). It is LGPL-safe, needs no GPU, and works on any PC.
- Not measured: true latency, long sessions, poor networks, other GPUs, clean exit code after Ctrl+C (no ffmpeg left behind).

### Updated recommendation
Use **`libopenh264` as the default** (no GPU needed, clean decode, low bandwidth) and **`h264_nvenc` as an optional faster/GPU path** once the first-connect decoder error is understood. Keep user-supplied libx264 as the advanced option. Still to do: tune OpenH264 for sharper text (higher bitrate target, frame-skip setting) and investigate the NVENC start-up error.

## Frame-rate test (iPhone Safari, Codex/owner-reported)
| Setting | Result |
|---|---|
| OpenH264, 15 fps, 2500 kbps | ~15 fps, 0 errors, ffmpeg ~1.8% CPU. Smaller text blurry. |
| OpenH264, 30 fps, 4000 kbps | ~30 fps, 0 errors, ~3.8% CPU. Smoother cursor, delay felt nearly 1:1. |
| NVENC, 30 fps, 4000 kbps | Similar to OpenH264 at 30 fps, small text slightly clearer, ~3.1% CPU. |
| NVENC, 30 fps, 6000 kbps | Owner's favourite, ~3.7% CPU. |
All runs: 0 frames dropped on the PC. NVENC still shows one start-up decoder error per connection, then recovers.
New default settings: libopenh264, 30 fps, 4000 kbps (licence-clean). NVENC at 6000 kbps is the optional best-quality choice. Existing config files keep their own values.
