# Encoder licensing decision (Nexus video)

Status: **proposed, awaiting owner approval and a hardware probe.** Not legal advice.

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
