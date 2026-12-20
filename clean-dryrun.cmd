@echo off
rem Dry run: shows what the default (safe) rules would clean. Nothing is deleted.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CleanC.ps1" %*
echo.
pause
