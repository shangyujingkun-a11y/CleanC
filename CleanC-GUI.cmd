@echo off
rem CleanC GUI - double click this file.
rem Launches the native exe in dist\ (build it with build-exe.ps1). Windows asks for administrator rights.
rem If the exe is missing, run build-exe.ps1 first.
cd /d "%~dp0"
if not exist "%~dp0dist\CleanC.exe" goto build_first
start "" "%~dp0dist\CleanC.exe"
exit /b 0
:build_first
echo dist\CleanC.exe not found - run build-exe.ps1 first
pause
