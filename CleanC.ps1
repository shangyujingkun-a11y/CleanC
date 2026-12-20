<#
  CleanC.ps1 -- command line front-end. ALL logic lives in CleanCEngine.ps1 (same rule files the GUI uses).
  GUI: CleanC.exe (native C# build, sources in src\)   |   Rules: rules.default.json (+ rules.local.json)   |   Profiles: profiles.json

    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1                    # dry run, default (safe) items
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply             # apply default items
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -All        # include notice / caution items
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Category browser,dev
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -List              # print categories + rules
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -ListShaders       # print shader cache items

  Legacy switches -Tier 1 / 1,2 / 3 are still accepted and mapped:
    1 = safe defaults, 2 = + notice, 3 = + caution.
#>
[CmdletBinding()]
param(
    [switch]$Apply,
    [string[]]$Category = @(),
    [switch]$All,
    [int[]]$Tier = @(),
    [switch]$Quiet,
    [switch]$List,
    [switch]$ListShaders,
    [string]$Root = '',
    [string]$Log = ''
)

$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$here = $Root
if (-not $here) { $here = Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $here) { $here = (Get-Location).Path }
if (-not $Log) { $Log = Join-Path $here 'clean-log.txt' }

. (Join-Path $here 'CleanCEngine.ps1')

$catalog = Get-CleanCatalog -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
$rules = @($catalog.Rules)
$cats = @($catalog.Categories)
if (-not $rules -or $rules.Count -eq 0) {
    Write-Host ('no rules found in ' + $here) -ForegroundColor Red
    exit 3
}
$shaderItems = @(Get-CleanShaderItems -File (Join-Path $here 'shaders.json'))

if ($List) {
    Write-Host ''
    Write-Host '===== CleanC rule set =====' -ForegroundColor Cyan
    foreach ($c in $cats) {
        Write-Host ('--- {0}  ({1}) ---' -f $c.id, $c.name) -ForegroundColor Yellow
        foreach ($r in @($rules | Where-Object { $_.category -eq $c.id })) {
            $state = 'on '
            if ($r.enabled -eq $false) { $state = 'off' }
            $chk = '   '
            if ($r.defaultCheck -eq $true) { $chk = '[x]' }
            Write-Host ('  {0} {1}  {2,-34} {3,-46} {4}' -f $chk, $state, $r.id, $r.desc, $r.risk)
        }
    }
    Write-Host ''
    exit 0
}

if ($ListShaders) {
    Write-Host ''
    Write-Host '===== CleanC shader caches =====' -ForegroundColor Cyan
    foreach ($it in $shaderItems) {
        $mg = ''
        if ($it.migratable -eq $true) { $mg = 'migratable' }
        Write-Host ('  [{0}] {1,-12} {2,-24} {3}' -f $it.group, $it.id, $it.desc, $mg)
    }
    Write-Host ''
    exit 0
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$freeBefore = Get-CleanFreeBytes -Drive 'C:'

# ---- decide which rules run ----
$allowNotice = $All.IsPresent
$allowCaution = $All.IsPresent
if ($Tier.Count -gt 0) {
    if ($Tier -contains 2) { $allowNotice = $true }
    if ($Tier -contains 3) { $allowNotice = $true; $allowCaution = $true }
}
$selected = New-Object System.Collections.Generic.List[object]
foreach ($r in $rules) {
    if ($r.enabled -eq $false) { continue }
    if ($Category.Count -gt 0 -and ($Category -notcontains [string]$r.category)) { continue }
    $want = ($r.defaultCheck -eq $true)
    if ($r.risk -eq 'notice' -and $allowNotice) { $want = $true }
    if ($r.risk -eq 'caution' -and $allowCaution) { $want = $true }
    if ($r.risk -eq 'caution' -and -not $allowCaution -and $r.defaultCheck -eq $true) { $want = $false }
    if ($want) { $selected.Add($r) }
}

$script:Lines = New-Object System.Collections.Generic.List[string]
function Say {
    param([string]$Text, [string]$Color = 'Gray')
    if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color }
    $script:Lines.Add(('{0}  {1}' -f (Get-Date -Format 'HH:mm:ss'), $Text))
}

Say ''
$mode = 'DRY RUN'
if ($Apply) { $mode = 'APPLY' }
$catLabel = 'all'
if ($Category.Count -gt 0) { $catLabel = ($Category -join ',') }
Say ('===== CleanC  |  {0}  |  categories: {1}  |  selected: {2}  |  admin: {3} =====' -f $mode, $catLabel, $selected.Count, $isAdmin) 'Cyan'
if (-not $isAdmin) { Say 'NOT elevated: system folders will be skipped (right-click > Run as administrator)' 'Yellow' }
Say ('Free before: {0:N2} GB     rules: {1}' -f ($freeBefore / 1GB), $rules.Count) 'Cyan'
Say ('Log: {0}' -f $Log) 'DarkGray'

$rows = New-Object System.Collections.Generic.List[object]
$totalFreed = 0.0
$totalLocked = 0

foreach ($r in $selected) {
    $label = [string]$r.desc
    if (-not $label) { $label = [string]$r.id }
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

try {
    if ($script:Lines.Count -gt 0) {
        Add-Content -LiteralPath $Log -Value '' -Encoding UTF8
        $script:Lines | Add-Content -LiteralPath $Log -Encoding UTF8
    }
} catch { }
exit 0
