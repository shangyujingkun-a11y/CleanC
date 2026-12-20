<#
  build-exe.ps1 -- package the GUI into a standalone exe using PS2EXE.
  Produces dist\CleanC.exe plus the files it needs (rules, ui text, engine).

  Usage:
      powershell -NoProfile -ExecutionPolicy Bypass -File build-exe.ps1

  Notes:
    * installs the ps2exe module for the current user on first run (needs internet)
    * the exe embeds a "require administrator" manifest, so Windows shows the UAC
      prompt on every launch - that is intended, system folders need elevation
    * the exe is NOT self contained: the target machine must have Windows PowerShell
      5.1, which ships with Windows 10/11. The JSON rules stay outside the exe so you
      can edit them without rebuilding.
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

# --- exe file version comes from version.txt (v2.1.0 -> 2.1.0.0) ---
$fileVersion = '2.0.0.0'
try {
    $vraw = ([string](Get-Content -LiteralPath (Join-Path $here 'version.txt') -Raw)).Trim()
    if ($vraw -match '^v?(\d+)\.(\d+)(?:\.(\d+))?') {
        $v3 = '0'
        if ($Matches[3]) { $v3 = $Matches[3] }
        $fileVersion = ('{0}.{1}.{2}.0' -f $Matches[1], $Matches[2], $v3)
    }
} catch { }

Write-Host ''
Write-Host '===== CleanC exe builder =====' -ForegroundColor Cyan
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'note: not elevated. Building works anyway; the exe will ask for admin when run.' -ForegroundColor Yellow
}

# --- title / version come from ui-text.json so this script stays ASCII ---
$title = 'CleanC'
try {
    $ui = (Get-Content -LiteralPath (Join-Path $here 'ui-text.json') -Raw -Encoding UTF8) | ConvertFrom-Json
    if ($ui.title) { $title = [string]$ui.title }
} catch { }

# --- 1. make sure ps2exe is available ---
$have = Get-Module -ListAvailable -Name ps2exe
if (-not $have) {
    Write-Host 'installing ps2exe module (current user)...' -ForegroundColor Yellow
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        if (-not (Get-PackageProvider -Name NuGet -ErrorAction SilentlyContinue)) {
            Install-PackageProvider -Name NuGet -Force -Scope CurrentUser | Out-Null
        }
        Set-PSRepository -Name PSGallery -InstallationPolicy Trusted -ErrorAction SilentlyContinue
        Install-Module ps2exe -Scope CurrentUser -Force -AllowClobber
    } catch {
        Write-Host ('FAILED to install ps2exe: ' + $_.Exception.Message) -ForegroundColor Red
        Write-Host 'Manual alternative: download the ps2exe module and extract to' -ForegroundColor Yellow
        Write-Host ('  ' + (Join-Path $env:USERPROFILE 'Documents\WindowsPowerShell\Modules\ps2exe'))
        exit 1
    }
}
Import-Module ps2exe -Force
Write-Host ('ps2exe ready: ' + (Get-Module ps2exe).Version) -ForegroundColor Green

# --- 2. compile ---
if (-not (Test-Path -LiteralPath $OutDir)) { $null = New-Item -ItemType Directory -Path $OutDir -Force }
$exe = Join-Path $OutDir 'CleanC.exe'
if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }

$args = @{
    inputFile    = (Join-Path $here 'app.ps1')
    outputFile   = $exe
    noConsole    = $true
    STA          = $true
    requireAdmin = $true
    title        = $title
    description  = 'Universal cleanup, shader caches, per-app data, extra drives (CleanC)'
    product      = 'CleanC'
    company      = 'local'
    version      = $fileVersion
    verbose      = $false
}
if ($IconFile -and (Test-Path -LiteralPath $IconFile)) { $args['iconFile'] = $IconFile }
Write-Host ('icon     : ' + $(if ($args['iconFile']) { $IconFile } else { '(default)' })) -ForegroundColor Green
Write-Host ('version  : ' + $fileVersion) -ForegroundColor Green

Write-Host 'compiling...' -ForegroundColor Yellow
Invoke-PS2EXE @args

if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host 'compile failed: exe not produced' -ForegroundColor Red
    exit 1
}

# --- 3. copy the files the exe needs next to it ---
$deps = @('CleanCEngine.ps1', 'page-clean.ps1', 'page-shader.ps1', 'page-apps.ps1', 'page-drives.ps1', 'page-settings.ps1', 'rules.default.json', 'rules.local.json', 'profiles.json', 'shaders.json', 'ui-text.json', 'version.txt', 'discover.ps1', 'README.md', 'test-engine.ps1', 'check-project.ps1', 'CleanC.ico')
foreach ($d in $deps) {
    $src = Join-Path $here $d
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $OutDir -Force }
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

# --- 4. report ---
$exeItem = Get-Item -LiteralPath $exe
Write-Host ''
Write-Host '===== DONE =====' -ForegroundColor Green
Write-Host ('exe      : {0}  ({1:N0} KB)' -f $exe, ($exeItem.Length / 1KB))
Write-Host ('folder   : {0}' -f $OutDir)
Write-Host 'Contents of the folder:'
Get-ChildItem -LiteralPath $OutDir | Sort-Object Name | ForEach-Object { Write-Host ('  {0,-28} {1,8:N0} KB' -f $_.Name, ($_.Length / 1KB)) }
Write-Host ''
Write-Host 'Double click CleanC.exe to run. It will ask for administrator rights (UAC).' -ForegroundColor Cyan
Write-Host 'Note: app.ps1 loads page-*.ps1 from the same folder next to the exe; keep them together.' -ForegroundColor Cyan
Write-Host 'To move it to another PC, copy the whole dist folder (the JSON rules travel with it).' -ForegroundColor Cyan
