<#
  CleanC.ps1 -- command line front-end. ALL logic lives in CleanCEngine.ps1 (same engine the GUI uses).
  GUI: app.ps1   |   Rules: rules.default.json (+ rules.local.json)

    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1                  # dry run, tier 1
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply           # apply tier 1
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -Tier 1,2
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -ListTiers
#>
[CmdletBinding()]
param(
    [switch]$Apply,
    [int[]]$Tier = @(1),
    [switch]$Quiet,
    [switch]$ListTiers,
    [string]$Root = '',
    [string]$Log = ''
)

$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'

$here = $Root
if (-not $here) { $here = Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $here) { $here = (Get-Location).Path }
if (-not $Log) { $Log = Join-Path $here 'clean-log.txt' }

. (Join-Path $here 'CleanCEngine.ps1')

$rules = Get-CleanRules -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
if (-not $rules -or $rules.Count -eq 0) {
    Write-Host ('no rules found in ' + $here) -ForegroundColor Red
    exit 3
}

$script:Lines = New-Object System.Collections.Generic.List[string]
function Say {
    param([string]$Text, [string]$Color = 'Gray')
    if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color }
    $script:Lines.Add(('{0}  {1}' -f (Get-Date -Format 'HH:mm:ss'), $Text))
}

if ($ListTiers) {
    Write-Host ''
    Write-Host '===== CleanC rule set =====' -ForegroundColor Cyan
    foreach ($r in $rules) {
        $state = 'on '
        if ($r.enabled -eq $false) { $state = 'off' }
        Write-Host ('  tier {0}  [{1}]  {2,-32} {3}' -f $r.tier, $state, $r.id, $r.desc)
    }
    Write-Host ''
    exit 0
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$freeBefore = Get-CleanFreeBytes -Drive 'C:'

Say ''
Say ('===== CleanC  |  {0}  |  tiers {1}  |  admin: {2} =====' -f $(if ($Apply) { 'APPLY' } else { 'DRY RUN' }), ($Tier -join ','), $isAdmin) 'Cyan'
if (-not $isAdmin) { Say 'NOT elevated: system folders will be skipped (right-click > Run as administrator)' 'Yellow' }
Say ('Free before: {0:N2} GB     rules: {1}' -f ($freeBefore / 1GB), $rules.Count) 'Cyan'
Say ('Log: {0}' -f $Log) 'DarkGray'

$rows = New-Object System.Collections.Generic.List[object]
$totalFreed = 0.0
$totalLocked = 0

foreach ($r in $rules) {
    if ($r.enabled -eq $false) { continue }
    if (-not ($Tier -contains [int]$r.tier)) { continue }
    $label = [string]$r.desc
    if (-not $label) { $label = [string]$r.id }

    if ($r.type -eq 'dism') {
        Say ''
        Say '--- component store (DISM) ---' 'Yellow'
        if ($Apply) {
            Say '  running dism /StartComponentCleanup ...' 'DarkGray'
            $null = Invoke-CleanRule -Rule $r -Apply $true
            Say '  dism done'
        } else {
            Say '  (dry run - skipped)'
        }
        continue
    }
    if ($r.type -eq 'recyclebin') { Say ''; Say '--- recycle bin ---' 'Yellow' }

    $res = Invoke-CleanRule -Rule $r -Apply:$Apply
    if ($res.FreedMB -le 0) {
        if ($res.Note) { Say ('  skip (' + $res.Note + '): ' + $label) 'DarkGray' }
        continue
    }
    $totalFreed += $res.FreedMB
    $totalLocked += $res.Locked
    $rows.Add([pscustomobject]@{ MB = $res.FreedMB; Label = $label; Locked = $res.Locked; Note = $res.Note })
    $tail = ''
    if ($res.Locked -gt 0) { $tail = ('  [!] {0} locked' -f $res.Locked) }
    if ($res.Note) { $tail = $tail + ('  (' + $res.Note + ')') }
    if ($Apply) { Say ('  {0,-56} {1,9:N1} MB freed{2}' -f $label, $res.FreedMB, $tail) }
    else { Say ('  {0,-56} {1,9:N1} MB' -f $label, $res.FreedMB) }
}

$freeAfter = Get-CleanFreeBytes -Drive 'C:'
Say ''
Say '===== SUMMARY =====' 'Cyan'
foreach ($row in ($rows | Sort-Object MB -Descending | Select-Object -First 25)) {
    Say ('  {0,9:N1} MB  {1}' -f $row.MB, $row.Label)
}
Say ('  locked items: {0}' -f $totalLocked)
if ($Apply) {
    Say ('Free: {0:N2} GB -> {1:N2} GB   ({2:N2} GB reclaimed)' -f ($freeBefore / 1GB), ($freeAfter / 1GB), (($freeAfter - $freeBefore) / 1GB)) 'Green'
} else {
    Say ('DRY RUN: {0:N2} GB of candidates found. Re-run with -Apply to delete.' -f ($totalFreed / 1GB)) 'Yellow'
}
$dx = Get-CleanBytes ([Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\NVIDIA\DXCache'))
if ($dx -gt 4GB) {
    Say ('WARNING: NVIDIA DXCache is {0:N2} GB - cap the shader cache size in the NVIDIA app to keep it down.' -f ($dx / 1GB)) 'Red'
}

$script:Lines | Add-Content -LiteralPath $Log -Encoding UTF8
Add-Content -LiteralPath $Log -Value '' -Encoding UTF8
exit 0
