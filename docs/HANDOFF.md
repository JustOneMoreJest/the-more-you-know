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
Status: **ready for Codex** (branch `encoder-compare`)

Goal: live phone test of the LGPL-safe encoders in `companion/h264-spike`, compared with the libx264 numbers already recorded.
New in this branch: `--encoder h264_nvenc` and `--encoder libopenh264`. Copilot only tested that the program builds and that the
AUD-insert filter works on libx264 output on Linux. **The NVENC and OpenH264 arguments have never been run.** Expect bugs; report exact ffmpeg errors.
The page `tools/nexus/spike-h264.html` is already on Pages, so no page merge is needed. The test program runs from this branch.

Steps for Codex (no admin needed):
1. `git fetch origin && git checkout encoder-compare && git pull`
2. `cd companion/h264-spike && dotnet build`. Report the result.
3. Use the LGPL ffmpeg already in `%USERPROFILE%\ffmpeg-lgpl` (if it was deleted, ask the owner before re-downloading BtbN's `win64-lgpl` release).
4. Run (reuse the cert in `$HOME\nexus-spike`; renew with `tailscale cert` if expired). Show the owner the session token each time:
   `dotnet run -- --cert $HOME\nexus-spike\pc.crt --key $HOME\nexus-spike\pc.key --bind <tailscale-ip> --port 8443 --ffmpeg $HOME\ffmpeg-lgpl\bin\ffmpeg.exe --encoder <encoder> --width 1280 --fps 15 --bitrate 2500`
5. Owner opens https://justonemorejest.github.io/the-more-you-know/tools/nexus/spike-h264.html on the iPhone (Tailscale on), Connect, Start video.
   If the page cannot decode, record the exact log text. Test `h264_nvenc` first, then `libopenh264`.
   Use Wi-Fi first; for `h264_nvenc` also try mobile data.
6. Record for each run: phone log (`decoded fps`, `kbps`, `errors`), PC console (`bitrate`, `dropped`, `send rate`), any ffmpeg warnings or errors,
   whether the cursor shows, and the owner's plain-words view on text sharpness and delay compared with the earlier libx264 stream.
   Earlier libx264 at 1280/2500 for reference: 15 fps, about 2.1-2.4 Mbps, 0 dropped, 0 errors, ffmpeg CPU about 2.5%.
7. Sample CPU for `ffmpeg.exe` and, if easy, GPU "Video Encode" use (Task Manager > Performance > GPU) while streaming something with movement.
8. Check that Disconnect and Ctrl+C leave no `ffmpeg.exe` running.
9. Write results below, commit only `docs/HANDOFF.md` (plus any fix, explained) to a new branch `encoder-compare-results`, and push. Do not merge.

## Previous task (done): encoder probe on branch `encoder-licensing`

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

Branch: encoder-results. Only this handoff document changed. No streaming or code changes were performed.

Codex found an NVIDIA GeForce RTX 5060 (driver 32.0.16.2147) and AMD Ryzen 7 5700. There is no Intel CPU or Intel integrated graphics.

The owner approved downloading BtbN's 64-bit LGPL static FFmpeg build. The ZIP matched both the release SHA-256 manifest and GitHub's asset digest. Defender scans of the ZIP and extracted folder reported no matching detections. The executable was unsigned, so this does not establish its publisher identity or prove it harmless. It was kept separate from the existing FFmpeg and PATH was unchanged.

Version: ffmpeg version n9.1-55-g7b14643730-20261221 Copyright (c) 2000-2026 the FFmpeg developers

configuration: --prefix=/ffbuild/prefix --pkg-config-flags=--static --pkg-config=pkg-config --cross-prefix=x86_64-w64-mingw32- --arch=x86_64 --target-os=mingw32 --enable-version3 --disable-debug --disable-w32threads --enable-pthreads --enable-iconv --enable-zlib --enable-libxml2 --enable-libzimg --enable-libvmaf --enable-fontconfig --enable-libharfbuzz --enable-libfreetype --enable-libfribidi --enable-lcms2 --enable-vulkan --enable-libdav1d --enable-libvorbis --enable-librav1e --enable-librsvg --disable-libxcb --disable-xlib --disable-libpulse --enable-gmp --enable-lzma --enable-liblcevc-dec --enable-opencl --enable-amf --enable-libaom --disable-avisynth --enable-chromaprint --disable-libdavs2 --disable-libdvdread --disable-libdvdnav --disable-libfdk-aac --enable-ffnvcodec --enable-cuda-llvm --disable-frei0r --enable-libgme --enable-libkvazaar --enable-libaribb24 --enable-libaribcaption --enable-libass --enable-libbluray --enable-libcurl --enable-libjxl --enable-libmp3lame --enable-libopus --enable-libplacebo --enable-librist --enable-libssh --enable-libtheora --enable-libvpx --enable-libwebp --enable-libzmq --enable-lv2 --enable-libvpl --enable-openal --enable-liboapv --enable-libopencore-amrnb --enable-libopencore-amrwb --enable-libopenh264 --enable-libopenjpeg --enable-libopenmpt --disable-librubberband --enable-schannel --enable-sdl2 --enable-libsnappy --enable-libsoxr --enable-libsrt --enable-libsvtav1 --enable-libtwolame --enable-libuavs3d --disable-libdrm --enable-vaapi --enable-vapoursynth --disable-libvidstab --enable-libvvenc --disable-whisper --disable-libx264 --disable-libx265 --disable-libxavs2 --disable-libxvid --disable-libzvbi --extra-cflags=-DLIBTWOLAME_STATIC --extra-cxxflags= --extra-libs=-lgomp --extra-ldflags=-pthread --extra-ldexeflags= --cc=x86_64-w64-mingw32-gcc --cxx=x86_64-w64-mingw32-g++ --ar=x86_64-w64-mingw32-gcc-ar --ranlib=x86_64-w64-mingw32-gcc-ranlib --nm=x86_64-w64-mingw32-gcc-nm --extra-version=20261221

The configuration contained neither --enable-gpl nor --enable-nonfree. The encoder listing included h264_nvenc, h264_qsv, h264_amf, libopenh264 and h264_mf.

Codex ran local 10-second desktop captures at 1280 width and 15 FPS, cursor on, yuv420p, 2500k target, with -bf 0. No pixel-format rejection was observed in the successful runs.

| Encoder | Result | Elapsed | File size |
|---|---|---|---|
| h264_nvenc | Success | 10.26 s | 1,999,635 bytes |
| h264_qsv | Failed, exit -1313558101 | 0.20 s | 0 bytes |
| h264_amf | Failed, exit -1313558101 | 0.19 s | 0 bytes |
| libopenh264 | Success | 10.20 s | 835,421 bytes |
| h264_mf | Success | 10.22 s | 2,383,470 bytes |

QSV reported: Error creating a MFX session: -9. The current mfx implementation is not supported, try next mfx implementation.
AMF reported: DLL amfrt64.dll failed to open; Failed to create hardware device context (AMF) : Unknown error occurred.

The owner viewed the NVENC sample. They could not reliably compare its quality with the earlier phone stream and thought the difference might be due to display size. No firm quality ranking was established. The temporary recordings and their folder were deleted after review.

NVENC worked for local recording. Live streaming quality and latency for this LGPL build were not tested. No administrator access, firewall changes, or merges were used.
For each task Codex reports: branch and commit, what changed and why, what was tested and the results,
what is still untested, and any approvals needed from the owner.

## Questions for the owner
_(empty)_
