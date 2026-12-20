<#
  discover.ps1 -- READ ONLY scanner that proposes cleanup rules for THIS machine.
  Run this first on a new PC: it finds cache/log/versioned folders that the generic
  ruleset does not know about, measures them, and writes:

      rules.suggested.json   proposals, every one with "enabled": false

  Review that file, flip "enabled" to true for the ones you trust, and either merge it
  into rules.local.json by hand or re-run with -Merge to append them automatically.

  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File discover.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File discover.ps1 -MinMB 50 -Merge
#>
[CmdletBinding()]
param([int]$MinMB = 20, [switch]$Merge, [switch]$Quiet)

$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'

$root = Split-Path -Parent $MyInvocation.MyCommand.Definition
if (-not $root) { $root = (Get-Location).Path }
$outFile = Join-Path $root 'rules.suggested.json'
$localFile = Join-Path $root 'rules.local.json'

function Say {
    param([string]$Text, [string]$Color = 'Gray')
    if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color }
}

function Get-Bytes {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return -1 }
    $it = Get-Item -LiteralPath $Path -Force
    if (-not $it.PSIsContainer) { return [double]$it.Length }
    $out = & robocopy $Path 'NULL' /L /S /NJH /BYTES /NFL /NDL /XJ /R:0 /W:0 2>$null
    $raw = @($out) -split "`r?`n"
    $hit = @($raw | Where-Object { $_ -match ':\s+\d+(\s+\d+){5}' })
    if ($hit.Count -ge 3) {
        $v = (($hit[2] -split ':\s+', 2)[1] -split '\s+' | Where-Object { $_ -ne '' } | Select-Object -First 1)
        return [double]$v
    }
    return 0
}

function Convert-ToTemplate {
    param([string]$Path)
    $p = $Path
    $pairs = @(
        @($env:USERPROFILE, '%USERPROFILE%'),
        @($env:LOCALAPPDATA, '%LOCALAPPDATA%'),
        @($env:APPDATA, '%APPDATA%'),
        @($env:ProgramData, '%PROGRAMDATA%'),
        @(${env:ProgramFiles(x86)}, '%ProgramFiles(x86)%'),
        @($env:ProgramFiles, '%ProgramFiles%'),
        @($env:windir, '%WINDIR%')
    )
    foreach ($pr in $pairs) {
        if (-not $pr[0]) { continue }
        $p = $p -replace [regex]::Escape($pr[0]), $pr[1]
    }
    return $p
}

function New-RuleId {
    param([string]$Path)
    $leaf = Split-Path -Leaf $Path
    $slug = ($leaf -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLowerInvariant()
    if ($slug.Length -gt 28) { $slug = $slug.Substring(0, 28) }
    if (-not $slug) { $slug = 'dir' }
    return ('disc-' + $slug)
}

$roots = @($env:LOCALAPPDATA, $env:APPDATA, $env:ProgramData, $env:ProgramFiles, ${env:ProgramFiles(x86)})
$cacheNames = '^(cache|caches|gpucache|code cache|dawncache|shadercache|grshadercache|cachestorage|service worker|crashpad|crashdumps|log|logs|blob_storage|tmp|temp|downloads?|updates?|webcache|htmlcache|filesystemcache|mediasdk_log|pending|installer|installers)$'
$skipDir = '\\node_modules\\|\\venv\\|\\\.git\\|\\\.vscode\\|\\WindowsApps\\|\\DriverStore\\|\\Package Cache\\'

Say ''
Say '===== CleanC discovery (read only) =====' 'Cyan'
Say ('Roots: ' + ($roots -join ' , '))

$found = @()
$versionGroups = @{}
$updaters = @()

foreach ($r in $roots) {
    if (-not (Test-Path -LiteralPath $r)) { continue }
    Say ''
    Say ('--- scanning ' + $r) 'Yellow'
    $dirs = @(Get-ChildItem -LiteralPath $r -Directory -Recurse -Depth 3 -Force -ErrorAction SilentlyContinue)
    Say ('    {0} folders seen' -f $dirs.Count) 'DarkGray'

    foreach ($d in $dirs) {
        if ($d.FullName -match $skipDir) { continue }
        $isReparse = $d.Attributes -band [IO.FileAttributes]::ReparsePoint

        if ($d.Name -match '^(?<base>.+)-(?<ver>\d+\.\d+\.\d+[^\\]*)$') {
            $base = $Matches['base']
            if (-not $versionGroups.ContainsKey($base)) { $versionGroups[$base] = @() }
            $versionGroups[$base] += $d
            continue
        }
        if ($d.Name -match '-updater$') { $updaters += $d; continue }
        if ($d.Name -notmatch ('(?i)' + $cacheNames)) { continue }
        if ($isReparse) { Say ('    skip junction: ' + $d.FullName) 'DarkGray'; continue }

        $b = Get-Bytes $d.FullName
        if ($b -lt ($MinMB * 1MB)) { continue }
        $found += [pscustomobject]@{ MB = [math]::Round($b / 1MB, 1); Path = $d.FullName }
    }
}

Say ''
Say '===== CACHE-LIKE FOLDERS OVER THRESHOLD =====' 'Cyan'
$rules = New-Object System.Collections.Generic.List[object]
$seenIds = @{}
foreach ($f in ($found | Sort-Object MB -Descending)) {
    $tmpl = Convert-ToTemplate $f.Path
    $id = New-RuleId $f.Path
    if ($seenIds.ContainsKey($id)) { $seenIds[$id] = $seenIds[$id] + 1; $id = $id + '-' + $seenIds[$id] } else { $seenIds[$id] = 1 }
    Say ('{0,9:N1} MB  {1}' -f $f.MB, $tmpl)
    $rules.Add([pscustomobject]@{
            id           = $id
            category     = 'discovered'
            type         = 'clear'
            path         = $tmpl
            risk         = 'caution'
            defaultCheck = $false
            enabled      = $false
            desc         = ('DISCOVERED: review me - ' + (Split-Path -Leaf $f.Path))
            detail       = 'Folder found by discover.ps1 - check its contents before enabling.'
        })
}

Say ''
Say '===== VERSIONED FOLDERS (several versions side by side) =====' 'Cyan'
foreach ($k in $versionGroups.Keys) {
    $list = @($versionGroups[$k] | Sort-Object LastWriteTime -Descending)
    if ($list.Count -lt 2) { continue }
    $old = @($list | Select-Object -Skip 1)
    $tot = 0
    foreach ($o in $old) { $b = Get-Bytes $o.FullName; if ($b -gt 0) { $tot += $b } }
    if ($tot -lt ($MinMB * 1MB)) { continue }
    $parent = Split-Path -Parent $list[0].FullName
    Say ('{0,9:N1} MB reclaimable by keeping the newest of {1} in {2}' -f ($tot / 1MB), $list.Count, (Convert-ToTemplate $parent))
    $rules.Add([pscustomobject]@{
            id           = New-RuleId $parent
            category     = 'discovered'
            type         = 'keepnewest'
            path         = (Convert-ToTemplate $parent)
            keep         = 1
            risk         = 'caution'
            defaultCheck = $false
            enabled      = $false
            desc         = ('DISCOVERED: keep newest version only - ' + (Split-Path -Leaf $parent))
            detail       = 'Several versioned folders side by side - keeps the newest one only.'
        })
}

Say ''
Say '===== *-updater FOLDERS (always safe to delete) =====' 'Cyan'
if ($updaters.Count -eq 0) { Say '  none' 'DarkGray' }
foreach ($u in $updaters) {
    $b = Get-Bytes $u.FullName
    Say ('{0,9:N1} MB  {1}' -f ($b / 1MB), (Convert-ToTemplate $u.FullName))
}

$obj = [pscustomobject]@{ schema = 2; _comment = 'Generated by discover.ps1. Review each rule and set enabled=true before use.'; rules = $rules }
$obj | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $outFile -Encoding UTF8
Say ''
Say ('WROTE {0} proposals to {1}' -f $rules.Count, $outFile) 'Green'

if ($Merge) {
    $existing = $null
    if (Test-Path -LiteralPath $localFile) {
        $existing = (Get-Content -LiteralPath $localFile -Raw -Encoding UTF8) | ConvertFrom-Json
    }
    $merged = New-Object System.Collections.Generic.List[object]
    if ($existing -and $existing.rules) { foreach ($r in $existing.rules) { $merged.Add($r) } }
    $have = @{}
    foreach ($r in $merged) { $have[$r.id] = $true }
    foreach ($r in $rules) {
        if ($have.ContainsKey($r.id)) { continue }
        $merged.Add($r)
    }
    $outObj = [pscustomobject]@{ schema = 2; _comment = 'Merged by discover.ps1; flip enabled=true per rule after review.'; rules = $merged }
    $outObj | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $localFile -Encoding UTF8
    Say ('MERGED into {0} (still disabled until you set enabled=true)' -f $localFile) 'Green'
}
Say ''
