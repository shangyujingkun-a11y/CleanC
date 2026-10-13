@echo off
rem Real cleanup: tier 1 + tier 2 (game shader caches, dev caches).
cd /d "%~dp0"
echo This deletes caches only (no documents, no saves). Tier 1+2.
echo Press Ctrl+C to cancel, or
pause
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CleanC.ps1" -Apply -Tier 1,2 %*
echo.
pause
