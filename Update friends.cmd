@echo off
setlocal
cd /d "%~dp0"
echo MTG Fabric - Windows update
echo Close the Unity editor first. Nothing uploads until you type YES.
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\release.ps1" -Interactive
set "result=%errorlevel%"
if not "%result%"=="0" echo Update failed. See the error above.
pause
exit /b %result%
