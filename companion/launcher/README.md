# Start Nexus shortcut

1. Double-click `Make Desktop Shortcut.cmd` once. A "Start Nexus" icon appears on your Desktop.
2. Double-click "Start Nexus" whenever you want to use Nexus. A window opens and the companion runs in it. Keep it open.
3. Type `pair` in that window for a new phone code, or `quit` to stop.

It runs `dotnet run -c Release` on the companion in this repository using your existing settings (`%LOCALAPPDATA%\NexusCompanion\config.json`), as a normal user (no admin). The first start builds the program and takes longer. After you update the repository, the next start rebuilds automatically.

Needs the .NET 8 SDK (already installed if you have run the companion before).

Not included yet: starting automatically at sign-in, a tray icon, or a packaged installer.
