<#
  CleanC.ps1 -- portable C: drive cleanup engine (v3)
  ===================================================
  Rules live in JSON files next to this script, so the SAME script can be copied to
  another PC; only the rules file changes.

    rules.default.json   generic rules that apply to most Windows PCs
    rules.local.json     optional, machine specific; overrides default by rule id

  Usage (elevated PowerShell recommended):
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1                 # dry run, tier 1
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply          # apply tier 1
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -Tier 1,2
    powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -ListTiers      # show what runs

  Safety model:
    * dry run by default; nothing is deleted without -Apply
    * every target must live on the allowed drive (default C:), be at least 2 path
      levels deep, and may not be one of the protected system/user folders
    * junctions / symlinks are skipped unless a rule sets "allowJunction": true
      (that is what stops a C: cleanup from deleting data on D:)
    * the engine never deletes a directory that a rule points at unless the rule
      type is "delete" -- "clear" only empties it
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

# ---------------------------------------------------------------- bootstrap
$root = $Root
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Definition }
if (-not $root) { $root = (Get-Location).Path }
$defFile = Join-Path $root 'rules.default.json'
$locFile = Join-Path $root 'rules.local.json'
if (-not $Log) { $Log = Join-Path $root 'clean-log.txt' }

$script:Freed = 0
$script:Candidates = 0
$script:Locked = 0
$script:Rows = New-Object System.Collections.Generic.List[object]
$script:LogLines = New-Object System.Collections.Generic.List[string]
$script:AllowedDrive = 'C:'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

function Say {
    param([string]$Text, [string]$Color = 'Gray')
    if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color }
    $script:LogLines.Add(('{0}  {1}' -f (Get-Date -Format 'HH:mm:ss'), $Text))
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

# ---------------------------------------------------------------- safety
$script:Protected = @(
    'c:\windows',
    'c:\program files',
    'c:\program files (x86)',
    'c:\programdata',
    'c:\users',
    'c:\windows\system32',
    'c:\windows\syswow64',
    'c:\windows\winsxs',
    'c:\windows\installer',
    'c:\windows\fonts',
    'c:\windows\servicing',
    'c:\windows\assembly',
    'c:\windows\systemapps',
    'c:\recovery',
    'c:\$recycle.bin',
    'c:\programdata\riot games\metadata',
    'c:\programdata\riot games\riotclientinstalls.json'
)
$script:ProtectedUser = @(
    'desktop', 'documents', 'pictures', 'videos', 'music', 'downloads', 'onedrive',
    'favorites', 'links', 'contacts', 'saved games', 'searches', 'appdata'
)
$script:ProtectedUserRoots = @(
    ($env:USERPROFILE).ToLowerInvariant(),
    "$($env:USERPROFILE)\desktop".ToLowerInvariant(),
    "$($env:USERPROFILE)\documents".ToLowerInvariant(),
    "$($env:USERPROFILE)\pictures".ToLowerInvariant(),
    "$($env:USERPROFILE)\videos".ToLowerInvariant(),
    "$($env:USERPROFILE)\music".ToLowerInvariant(),
    "$($env:USERPROFILE)\downloads".ToLowerInvariant(),
    "$($env:USERPROFILE)\onedrive".ToLowerInvariant(),
    "$($env:USERPROFILE)\appdata".ToLowerInvariant(),
    "$env:LOCALAPPDATA".ToLowerInvariant(),
    "$env:APPDATA".ToLowerInvariant()
)

# Returns $null when the path is safe to act on, otherwise a reason string.
function Test-TargetSafe {
    param([string]$Path, [bool]$AllowOtherDrive = $false, [bool]$AllowJunction = $false, [bool]$FileOp = $false)
    if (-not (Test-Path -LiteralPath $Path)) { return 'not found' }
    $item = Get-Item -LiteralPath $Path -Force
    $full = $item.FullName
    if ($full -match '^[A-Za-z]:\\?$') { return 'drive root' }
    if (-not $AllowOtherDrive) {
        if ($full.Substring(0, 2).ToUpperInvariant() -ne $script:AllowedDrive) {
            return ('outside ' + $script:AllowedDrive)
        }
    }
    $low = $full.TrimEnd('\').ToLowerInvariant()
    if ($script:Protected -contains $low) { return 'protected system path' }
    # directory-destroying rule types may not target a protected user root
    # (file rules may SEARCH there, they only delete matching files)
    if (-not $FileOp) {
        if ($script:ProtectedUserRoots -contains $low) { return 'protected user path' }
    }
    $parts = @($full.Split('\') | Where-Object { $_ -ne '' })
    if ($parts.Count -lt 3) { return 'too shallow (needs 3+ levels)' }
    # never target an ancestor of a protected folder
    foreach ($p in $script:Protected) {
        if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' }
    }
    foreach ($p in $script:ProtectedUserRoots) {
        if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' }
    }
    if (-not $AllowJunction) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            $tgt = ($item.Target | Select-Object -First 1)
            return ('junction/symlink -> ' + $tgt)
        }
    }
    return $null
}

# ---------------------------------------------------------------- actions
function Report {
    param([string]$Label, [double]$Freed, [double]$Was, [int]$Locked = 0)
    $script:Freed += $Freed
    $script:Locked += $Locked
    $script:Rows.Add([pscustomobject]@{ MB = [math]::Round($Freed / 1MB, 1); Label = $Label; Locked = $Locked })
    $tail = ''
    if ($Locked -gt 0) { $tail = ('  [!] {0} locked' -f $Locked) }
    if ($Apply) {
        Say ('  {0,-56} {1,9:N1} MB freed{2}' -f $Label, ($Freed / 1MB), $tail)
    } else {
        $script:Candidates += $Was
        Say ('  {0,-56} {1,9:N1} MB' -f $Label, ($Was / 1MB))
    }
}

function Invoke-Clear {
    param([string]$Dir, [string]$Label)
    $before = Get-Bytes $Dir
    if ($before -le 0) { return }
    if (-not $Apply) { Report -Label $Label -Freed 0 -Was $before; return }
    $locked = 0
    foreach ($i in @(Get-ChildItem -LiteralPath $Dir -Force)) {
        Remove-Item -LiteralPath $i.FullName -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $i.FullName) { $locked++ }
    }
    if ($locked -eq 0) { Report -Label $Label -Freed $before -Was $before; return }
    $after = Get-Bytes $Dir
    if ($after -lt 0) { $after = 0 }
    Report -Label $Label -Freed ($before - $after) -Was $before -Locked $locked
}

function Invoke-Delete {
    param([string]$Dir, [string]$Label)
    $before = Get-Bytes $Dir
    if ($before -le 0) { return }
    if (-not $Apply) { Report -Label $Label -Freed 0 -Was $before; return }
    Remove-Item -LiteralPath $Dir -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $Dir) {
        $after = Get-Bytes $Dir
        if ($after -lt 0) { $after = 0 }
        Report -Label $Label -Freed ($before - $after) -Was $before -Locked 1
    } else {
        Report -Label $Label -Freed $before -Was $before
    }
}

function Invoke-Files {
    param([string]$Dir, [string]$Filter, [string]$Label, [bool]$Recurse = $false)
    $files = @(Get-ChildItem -LiteralPath $Dir -Filter $Filter -Force -Recurse:$Recurse -File -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) { return }
    $before = ($files | Measure-Object Length -Sum).Sum
    if ($before -lt 1MB) { return }
    if (-not $Apply) { Report -Label $Label -Freed 0 -Was $before; return }
    $locked = 0
    foreach ($f in $files) {
        Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $f.FullName) { $locked++ }
    }
    Report -Label $Label -Freed $before -Was $before -Locked $locked
}

# keep the newest N children, remove the rest (for versioned folders)
function Invoke-KeepNewest {
    param([string]$Dir, [int]$Keep, [string]$Label)
    $kids = @(Get-ChildItem -LiteralPath $Dir -Force | Sort-Object LastWriteTime -Descending)
    if ($kids.Count -le $Keep) { return }
    $victims = @($kids | Select-Object -Skip $Keep)
    $before = 0
    foreach ($v in $victims) { $b = Get-Bytes $v.FullName; if ($b -gt 0) { $before += $b } }
    if ($before -le 0) { return }
    if (-not $Apply) { Report -Label $Label -Freed 0 -Was $before; return }
    foreach ($v in $victims) { Remove-Item -LiteralPath $v.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    Report -Label $Label -Freed $before -Was $before
}

# ---------------------------------------------------------------- config
function Load-Rules {
    param([string]$File)
    if (-not (Test-Path -LiteralPath $File)) { return @() }
    $raw = Get-Content -LiteralPath $File -Raw -Encoding UTF8
    if (-not $raw) { return @() }
    $obj = $null
    try { $obj = $raw | ConvertFrom-Json } catch { return @() }
    if ($obj -and $obj.rules) { return @($obj.rules) }
    if ($obj) { return @($obj) }
    return @()
}

$rules = New-Object System.Collections.Generic.List[object]
$index = @{}
foreach ($r in (Load-Rules -File $defFile)) {
    if (-not $r.id) { continue }
    $index[$r.id] = $rules.Count
    $rules.Add($r)
}
foreach ($r in (Load-Rules -File $locFile)) {
    if (-not $r.id) { continue }
    if ($index.ContainsKey($r.id)) { $rules[$index[$r.id]] = $r } else { $index[$r.id] = $rules.Count; $rules.Add($r) }
}

if ($rules.Count -eq 0) {
    Write-Host ('no rules found. expected: ' + $defFile) -ForegroundColor Red
    exit 3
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

# ---------------------------------------------------------------- run
$c0 = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$($script:AllowedDrive)'"
Say ''
Say ('===== CleanC  |  {0}  |  tiers {1}  |  admin: {2} =====' -f $(if ($Apply) { 'APPLY' } else { 'DRY RUN' }), ($Tier -join ','), $isAdmin) 'Cyan'
if (-not $isAdmin) { Say 'NOT elevated: system folders will be skipped (right-click > Run as administrator)' 'Yellow' }
Say ('Free before: {0:N2} GB     rules: {1}' -f ($c0.FreeSpace / 1GB), $rules.Count) 'Cyan'
Say ('Log: {0}' -f $Log) 'DarkGray'

foreach ($r in $rules) {
    if ($r.enabled -eq $false) { continue }
    if (-not ($Tier -contains [int]$r.tier)) { continue }
    $label = $r.desc
    if (-not $label) { $label = $r.id }

    if ($r.type -eq 'dism') {
        Say ''
        Say ('--- component store (DISM) ---') 'Yellow'
        if ($Apply) {
            Say '  running dism /StartComponentCleanup ...' 'DarkGray'
            $null = & cmd /c 'dism /Online /Cleanup-Image /StartComponentCleanup' 2>&1
            Say '  dism done'
        } else {
            Say '  (dry run - skipped)'
        }
        continue
    }
    if ($r.type -eq 'recyclebin') {
        Say ''
        Say '--- recycle bin ---' 'Yellow'
        $rb = [double]0
        if ($Apply) {
            $rb = Get-Bytes 'C:\$Recycle.Bin'
            Clear-RecycleBin -Force -ErrorAction SilentlyContinue
            if ($rb -gt 0) { Report -Label 'Recycle Bin' -Freed $rb -Was $rb }
        } else {
            $rb = Get-Bytes 'C:\$Recycle.Bin'
            if ($rb -gt 0) { Report -Label 'Recycle Bin' -Freed 0 -Was $rb }
        }
        continue
    }

    $path = [Environment]::ExpandEnvironmentVariables([string]$r.path)
    $allowOther = ($r.allowOtherDrives -eq $true)
    $allowJunction = ($r.allowJunction -eq $true)

    # wildcard rules expand to every matching directory
    $dirs = @()
    if ($path -match '[\*\?]') {
        $dirs = @(Get-ChildItem -Path $path -Directory -Force -ErrorAction SilentlyContinue)
    } else {
        $dirs = @($path)
    }
    if ($dirs.Count -eq 0) { continue }

    foreach ($d in $dirs) {
        if ($d -isnot [string]) { $d = $d.FullName }
        $fileOp = ($r.type -eq 'files')
        $reason = Test-TargetSafe -Path $d -AllowOtherDrive $allowOther -AllowJunction $allowJunction -FileOp $fileOp
        if ($reason) {
            if ($reason -ne 'not found') { Say ('  skip ({0}): {1}' -f $reason, $label) 'DarkGray' }
            continue
        }
        switch ($r.type) {
            'clear' { Invoke-Clear -Dir $d -Label $label }
            'delete' { Invoke-Delete -Dir $d -Label $label }
            'files' {
                $flt = [string]$r.filter
                if (-not $flt -or $flt -eq '*' -or $flt -eq '*.*') {
                    Say ('  skip (unsafe file filter): ' + $label) 'Red'
                } else {
                    Invoke-Files -Dir $d -Filter $flt -Label $label -Recurse ($r.recurse -eq $true)
                }
            }
            'keepnewest' {
                $k = 1
                if ($r.keep) { $k = [int]$r.keep }
                Invoke-KeepNewest -Dir $d -Keep $k -Label $label
            }
            'updater-scan' {
                $pat = '-updater$'
                if ($r.pattern) { $pat = [string]$r.pattern }
                foreach ($u in @(Get-ChildItem -LiteralPath $d -Directory -Force | Where-Object { $_.Name -match $pat })) {
                    $reason2 = Test-TargetSafe -Path $u.FullName -AllowOtherDrive $allowOther -AllowJunction $allowJunction
                    if ($reason2) { continue }
                    Invoke-Delete -Dir $u.FullName -Label ($label + ': ' + $u.Name)
                }
            }
            default { Say ('  unknown rule type "{0}" for {1}' -f $r.type, $r.id) 'Red' }
        }
    }
}

# ---------------------------------------------------------------- summary
$c1 = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$($script:AllowedDrive)'"
$dxPath = [Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\NVIDIA\DXCache')
$dx = Get-Bytes $dxPath
Say ''
Say '===== SUMMARY =====' 'Cyan'
foreach ($row in ($script:Rows | Sort-Object MB -Descending | Select-Object -First 25)) {
    if ($row.MB -le 0) { continue }
    Say ('  {0,9:N1} MB  {1}' -f $row.MB, $row.Label)
}
Say ('  locked items: {0}' -f (($script:Rows | Measure-Object -Property Locked -Sum).Sum))
if ($Apply) {
    Say ('Free: {0:N2} GB -> {1:N2} GB   ({2:N2} GB reclaimed)' -f ($c0.FreeSpace / 1GB), ($c1.FreeSpace / 1GB), (($c1.FreeSpace - $c0.FreeSpace) / 1GB)) 'Green'
} else {
    Say ('DRY RUN: {0:N2} GB of candidates found. Re-run with -Apply to delete.' -f ($script:Candidates / 1GB)) 'Yellow'
}
if ($dx -gt 4GB) {
    Say ('WARNING: NVIDIA DXCache is {0:N2} GB - cap the shader cache size in the NVIDIA app to keep it down.' -f ($dx / 1GB)) 'Red'
}

$script:LogLines | Add-Content -LiteralPath $Log -Encoding UTF8
Add-Content -LiteralPath $Log -Value '' -Encoding UTF8
exit 0
