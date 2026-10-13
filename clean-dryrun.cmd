@echo off
rem Dry run: shows what would be cleaned (tier 1). Nothing is deleted.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CleanC.ps1" -Tier 1 %*
echo.
pause
