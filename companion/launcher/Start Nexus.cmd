@echo off
rem Starts the Nexus companion. Keep this window open while you use Nexus; type "pair" for a new phone code, "quit" to stop.
title Nexus Companion
cd /d "%~dp0.."
where dotnet >nul 2>nul
if errorlevel 1 (
  echo The .NET SDK was not found. Install the .NET 8 SDK from https://dotnet.microsoft.com/download and try again.
  pause
  exit /b 1
)
dotnet run -c Release --project "Nexus.Companion" -- serve
echo.
echo The companion has stopped.
pause
