@echo off
cd /d "%~dp0"
if not exist "bin\NullHour.exe" powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if exist "bin\NullHour.exe" start "" "%~dp0bin\NullHour.exe"
