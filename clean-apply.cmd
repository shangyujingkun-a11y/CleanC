@echo off
rem Real cleanup: safe + notice items (legacy -Tier 1,2 mapping; caution items are excluded).
rem Shader caches live on their own page in the GUI (app.ps1 / CleanC.exe).
cd /d "%~dp0"
echo This deletes caches and temp files only (no documents, no saves).
echo Press Ctrl+C to cancel, or
pause
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CleanC.ps1" -Apply -Tier 1,2 %*
echo.
pause
