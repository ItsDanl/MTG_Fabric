@echo off
rem Puts MTG Fabric's logs in one zip on your Desktop (works even if the game won't start).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0engine\collect-logs.ps1" -Install "%~dp0."
pause
