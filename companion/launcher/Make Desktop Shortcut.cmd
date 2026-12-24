@echo off
rem Puts a "Start Nexus" shortcut on your Desktop. Safe to run again.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$t = Join-Path '%~dp0' 'Start Nexus.cmd'; $s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Start Nexus.lnk')); $s.TargetPath = $t; $s.WorkingDirectory = '%~dp0'; $s.IconLocation = 'shell32.dll,18'; $s.Save()"
if errorlevel 1 (echo Could not create the shortcut.) else (echo Done. "Start Nexus" is now on your Desktop.)
pause
