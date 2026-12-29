<#
  build-exe.ps1 -- compile the native C# GUI (src\*.cs) into dist\CleanC.exe.

  Usage:
      powershell -NoProfile -ExecutionPolicy Bypass -File build-exe.ps1

  Notes:
    * uses the .NET Framework 4.x csc.exe compiler that ships with Windows 10/11
      (C# 5 language level), no SDK or NuGet package needed
    * the exe embeds a "require administrator" manifest, so Windows shows the UAC
      prompt on every launch - that is intended, system folders need elevation
    * the data files (rules*.json, shaders.json, profiles.json, ui-text.json, version.txt)
      stay outside the exe next to it so they can be edited without rebuilding
#>
[CmdletBinding()]
param([string]$OutDir = '', [string]$IconFile = '')

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
if (-not $OutDir) { $OutDir = Join-Path $here 'dist' }
if (-not $IconFile) {
    $defaultIcon = Join-Path $here 'CleanC.ico'
    if (Test-Path -LiteralPath $defaultIcon) { $IconFile = $defaultIcon }
}

# --- locate csc.exe (.NET Framework 4.x) ---
$csc = $null
foreach ($cand in @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe")) {
    if (Test-Path -LiteralPath $cand) { $csc = $cand; break }
}
if (-not $csc) {
    Write-Host 'csc.exe (.NET Framework 4.x) not found - cannot build' -ForegroundColor Red
    exit 1
}

# --- exe file version comes from version.txt (v2.1.0 -> 2.1.0.0) ---
$fileVersion = '2.0.0.0'
$verTxt = ''
try {
    $vraw = ([string](Get-Content -LiteralPath (Join-Path $here 'version.txt') -Raw)).Trim()
    $verTxt = $vraw
    if ($vraw -match '^v?(\d+)\.(\d+)(?:\.(\d+))?') {
        $v3 = '0'
        if ($Matches[3]) { $v3 = $Matches[3] }
        $fileVersion = ('{0}.{1}.{2}.0' -f $Matches[1], $Matches[2], $v3)
    }
} catch { }

Write-Host ''
Write-Host '===== CleanC native builder =====' -ForegroundColor Cyan
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'note: not elevated. Building works anyway; the exe will ask for admin when run.' -ForegroundColor Yellow
}

# --- title comes from ui-text.json so this script stays ASCII ---
$title = 'CleanC'
try {
    $ui = (Get-Content -LiteralPath (Join-Path $here 'ui-text.json') -Raw -Encoding UTF8) | ConvertFrom-Json
    if ($ui.title) { $title = [string]$ui.title }
} catch { }

# --- 1. check sources ---
$srcFiles = @(Get-ChildItem -LiteralPath (Join-Path $here 'src') -Filter '*.cs' -File | Sort-Object Name)
if ($srcFiles.Count -eq 0) {
    Write-Host 'src\*.cs not found - nothing to compile' -ForegroundColor Red
    exit 1
}

# --- 2. generated files: manifest + assembly info ---
if (-not (Test-Path -LiteralPath $OutDir)) { $null = New-Item -ItemType Directory -Path $OutDir -Force }
$genDir = Join-Path $OutDir '_gen'
if (Test-Path -LiteralPath $genDir) { Remove-Item -LiteralPath $genDir -Recurse -Force }
$null = New-Item -ItemType Directory -Path $genDir -Force

$manifest = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity version="1.0.0.0" name="CleanC.exe" type="win32"/>
  <description>CleanC</description>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <requestedExecutionLevel level="requireAdministrator" uiAccess="false"/>
      </requestedPrivileges>
    </security>
  </trustInfo>
</assembly>
'@
$manifestPath = Join-Path $genDir 'app.manifest'
[IO.File]::WriteAllText($manifestPath, $manifest, (New-Object System.Text.UTF8Encoding($false)))

function Esc-Str { param([string]$s) return ($s -replace '\\', '\\' -replace '"', '\"') }
$asmInfo = @"
using System.Reflection;
[assembly: AssemblyTitle("$(Esc-Str $title)")]
[assembly: AssemblyDescription("Universal cleanup, shader caches, per-app data, extra drives (CleanC)")]
[assembly: AssemblyProduct("CleanC")]
[assembly: AssemblyCompany("local")]
[assembly: AssemblyVersion("$fileVersion")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$(Esc-Str $verTxt)")]
"@
$asmInfoPath = Join-Path $genDir 'AssemblyInfo.cs'
[IO.File]::WriteAllText($asmInfoPath, $asmInfo, (New-Object System.Text.UTF8Encoding($true)))

# --- 3. compile ---
$exe = Join-Path $OutDir 'CleanC.exe'
if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }

$cscArgs = @(
    '-nologo', '-optimize+', '-target:winexe', '-warn:0',
    ('-out:' + $exe),
    ('-win32manifest:' + $manifestPath),
    '-r:System.dll', '-r:System.Core.dll', '-r:System.Drawing.dll', '-r:System.Windows.Forms.dll', '-r:System.Management.dll', '-r:System.IO.Compression.dll'
)
if ($IconFile -and (Test-Path -LiteralPath $IconFile)) { $cscArgs += ('-win32icon:' + $IconFile) }
$cscArgs += $asmInfoPath
$cscArgs += $srcFiles | ForEach-Object { $_.FullName }

Write-Host ('icon     : ' + $(if ($IconFile -and (Test-Path -LiteralPath $IconFile)) { $IconFile } else { '(default)' })) -ForegroundColor Green
Write-Host ('version  : ' + $fileVersion) -ForegroundColor Green
Write-Host ('sources  : ' + $srcFiles.Count + ' file(s)') -ForegroundColor Green
Write-Host 'compiling...' -ForegroundColor Yellow
& $csc @cscArgs
$cscExit = $LASTEXITCODE
Remove-Item -LiteralPath $genDir -Recurse -Force -ErrorAction SilentlyContinue
if ($cscExit -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    Write-Host ('compile failed (csc exit ' + $cscExit + ')') -ForegroundColor Red
    exit 1
}

# --- 4. copy the files the exe needs next to it ---
$deps = @('CleanCEngine.ps1', 'CleanC.ps1', 'rules.default.json', 'rules.local.json', 'profiles.json', 'shaders.json', 'ui-text.json', 'version.txt', 'discover.ps1', 'README.md', 'test-engine.ps1', 'check-project.ps1', 'CleanC.ico', 'logo64.png')
foreach ($d in $deps) {
    $src = Join-Path $here $d
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $OutDir -Force }
}
# obsolete host files from the previous PowerShell GUI build
foreach ($old in @('CleanC.Native.dll', 'CleanC.pdb', 'app.ps1', 'page-clean.ps1', 'page-shader.ps1', 'page-apps.ps1', 'page-drives.ps1', 'page-settings.ps1')) {
    $p = Join-Path $OutDir $old
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
}
foreach ($gen in @('_gen', '_shots')) {
    $p = Join-Path $OutDir $gen
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction SilentlyContinue }
}

# screenshots folder (README images; copied so dist\README.md renders outside the repo too)
$shots = Join-Path $here 'screenshots'
if (Test-Path -LiteralPath $shots) {
    $shotsDst = Join-Path $OutDir 'screenshots'
    if (-not (Test-Path -LiteralPath $shotsDst)) { $null = New-Item -ItemType Directory -Path $shotsDst -Force }
    Get-ChildItem -LiteralPath $shots -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $shotsDst -Force
    }
}

# --- 5. report ---
$exeItem = Get-Item -LiteralPath $exe
Write-Host ''
Write-Host '===== DONE =====' -ForegroundColor Green
Write-Host ('exe      : {0}  ({1:N0} KB)' -f $exe, ($exeItem.Length / 1KB))
Write-Host ('folder   : {0}' -f $OutDir)
Write-Host 'Contents of the folder:'
Get-ChildItem -LiteralPath $OutDir | Sort-Object Name | ForEach-Object { Write-Host ('  {0,-28} {1,8:N0} KB' -f $_.Name, ($_.Length / 1KB)) }
Write-Host ''
Write-Host 'Double click CleanC.exe to run. It will ask for administrator rights (UAC).' -ForegroundColor Cyan
Write-Host 'The exe reads its JSON rules from the same folder; keep them together.' -ForegroundColor Cyan
Write-Host 'To move it to another PC, copy the whole dist folder (the JSON rules travel with it).' -ForegroundColor Cyan
