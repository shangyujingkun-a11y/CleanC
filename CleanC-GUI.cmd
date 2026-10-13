@echo off
rem CleanC GUI - double click this file.
rem If it says "no admin rights", right click this file > Run as administrator,
rem or use the "以管理员身份重启" button inside the window.
cd /d "%~dp0"
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0app.ps1"
