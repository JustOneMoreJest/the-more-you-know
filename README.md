# The More You Know

A personal toolbox website hosted on GitHub Pages. Its first major tool is **Nexus**, a remote-access tool for using an iPhone to view and control a Windows PC.

Live site: https://justonemorejest.github.io/the-more-you-know/

## Layout
```
index.html            Tool Belt home page (reads tools/registry.json)
assets/               Shared CSS and JS
tools/registry.json   List of tools shown on the home page
tools/nexus/          Nexus interface (static; preview only so far)
companion/            Windows companion code (not deployed to Pages): `Nexus.Companion` (foundation) plus temporary spikes
docs/                 STATUS.md (feature status), feasibility.md (test results), HANDOFF.md (agent handoff)
```

## Run the website locally
No build step. From the repo root:
```
python3 -m http.server 8000
```
Then open http://localhost:8000/. Opening `index.html` directly will not list the tools, because it loads `tools/registry.json` over http(s).

## Add a tool
Add a folder under `tools/` and an entry in `tools/registry.json` (`id`, `name`, `description`, `path`, `status`, `enabled`).

## Status
See `docs/STATUS.md`. Networking and streaming feasibility results are in `docs/feasibility.md`.

## Principles
Free-first, GitHub Pages as the main site, unelevated Windows companion, private networking via Tailscale. Nothing is described as working unless it has been tested.

## Companion foundation (early)
`companion/Nexus.Companion` is the start of the real Windows app. It reads settings, writes a log, checks ffmpeg, and can run a pairing/sign-in server (`serve`). There is no video or remote control yet.

```
cd companion/Nexus.Companion
dotnet run -- init     # writes %LOCALAPPDATA%\NexusCompanion\config.json
# edit it: BindAddress (your Tailscale 100.x address), FfmpegPath
dotnet run -- check    # validates settings, reports ffmpeg licence/encoders
dotnet run -- serve    # pairing/sign-in server; type: pair | list | revoke <id> | disconnect | quit
cd ..\Nexus.Companion.Tests && dotnet test
```
It refuses non-Tailscale addresses, GPL or nonfree ffmpeg builds, and unknown encoders unless you explicitly opt in. See `docs/ENCODER-LICENSING.md`.
