# CleanCEngine.ps1 -- shared library. DOT-SOURCE this file, do not run it directly.
# Provides all cleanup primitives; the CLI (CleanC.ps1) is a thin front-end (the GUI is the native C# CleanC.exe).
# ASCII only: Windows PowerShell 5.1 reads BOM-less .ps1 as ANSI, so non-ASCII literals here
# would turn into mojibake. All display text lives in JSON (UTF-8) instead.

$script:CleanAllowedDrive = 'C:'

$script:CleanProtected = @(
    'c:\windows', 'c:\program files', 'c:\program files (x86)', 'c:\programdata', 'c:\users',
    'c:\windows\system32', 'c:\windows\syswow64', 'c:\windows\winsxs', 'c:\windows\installer',
    'c:\windows\fonts', 'c:\windows\servicing', 'c:\windows\assembly', 'c:\windows\systemapps',
    'c:\recovery', 'c:\$recycle.bin',
    'c:\windows.old',
    # launcher INSTALL LEDGERS (not caches): deleting these makes the launcher ask to
    # reinstall/repair the game even though all game files are still there
    'c:\programdata\riot games\metadata',
    'c:\programdata\riot games\riotclientinstalls.json'
)

$script:CleanProtectedUser = @(
    $env:USERPROFILE,
    "$env:USERPROFILE\Desktop", "$env:USERPROFILE\Documents", "$env:USERPROFILE\Pictures",
    "$env:USERPROFILE\Videos", "$env:USERPROFILE\Music", "$env:USERPROFILE\Downloads",
    "$env:USERPROFILE\OneDrive", "$env:USERPROFILE\Favorites", "$env:USERPROFILE\Contacts",
    "$env:USERPROFILE\Saved Games", "$env:USERPROFILE\Searches",
    "$env:USERPROFILE\AppData", $env:LOCALAPPDATA, $env:APPDATA,
    "$env:USERPROFILE\AppData\LocalLow",
    # app STATE, not cache: DLSS Swapper keeps its database (settings, game list, tracked
    # DLLs) directly in this folder -- clearing the folder resets it to first run
    "$env:LOCALAPPDATA\DLSS Swapper"
) | Where-Object { $_ } | ForEach-Object { $_.ToLowerInvariant() }

function Get-CleanBytes {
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

# Fast recursive file enumeration (.NET API instead of Get-ChildItem): an order of
# magnitude quicker over AppData-sized trees. Skips reparse points so junctions are
# never followed, and swallows access-denied per directory instead of aborting.
function Get-CleanFilesFast {
    param([string]$Root, [string]$Filter, [bool]$Recurse = $true)
    $out = New-Object System.Collections.Generic.List[object]
    if (-not $Filter) { return $out }
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($Root)
    while ($stack.Count -gt 0) {
        $d = $stack.Pop()
        try {
            foreach ($f in [System.IO.Directory]::EnumerateFiles($d, $Filter)) {
                try { $out.Add([System.IO.FileInfo]::new($f)) } catch { }
            }
        } catch { }
        if ($Recurse) {
            try {
                foreach ($sd in [System.IO.Directory]::EnumerateDirectories($d)) {
                    try {
                        $di = [System.IO.DirectoryInfo]::new($sd)
                        if ($di.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                        $stack.Push($sd)
                    } catch { }
                }
            } catch { }
        }
    }
    return $out
}

function Get-CleanFreeBytes {
    param([string]$Drive = 'C:')
    try { return [double]([System.IO.DriveInfo]::new($Drive)).AvailableFreeSpace } catch { return 0 }
}

# $null = safe; otherwise a short reason string
function Test-CleanTargetSafe {
    param(
        [string]$Path,
        [bool]$AllowOtherDrive = $false,
        [bool]$AllowJunction = $false,
        [bool]$FileOp = $false
    )
    if (-not (Test-Path -LiteralPath $Path)) { return 'missing' }
    $item = Get-Item -LiteralPath $Path -Force
    $full = $item.FullName
    if ($full -match '^[A-Za-z]:\\?$') { return 'drive root' }
    if (-not $AllowOtherDrive) {
        if ($full.Substring(0, 2).ToUpperInvariant() -ne $script:CleanAllowedDrive) { return 'other drive' }
    }
    $low = $full.TrimEnd('\').ToLowerInvariant()
    if ($script:CleanProtected -contains $low) { return 'protected system path' }
    $protectedTrees = @(
        'c:\windows\installer', 'c:\windows\winsxs', 'c:\windows\system32',
        'c:\windows\syswow64', 'c:\windows\systemapps', 'c:\windows\servicing',
        'c:\windows\assembly', 'c:\windows\fonts', 'c:\program files\windowsapps',
        'c:\$recycle.bin', 'c:\windows.old', 'c:\programdata\riot games\metadata'
    )
    foreach ($pt in $protectedTrees) {
        if ($low -eq $pt -or $low.StartsWith($pt + '\')) { return 'protected system path' }
    }
    if (-not $FileOp) {
        if ($script:CleanProtectedUser -contains $low) { return 'protected user path' }
    }
    $parts = @($full.Split('\') | Where-Object { $_ -ne '' })
    if ($parts.Count -lt 3) {
        $topOk = $false
        if ($parts.Count -eq 2 -and ($parts[1] -match '^(temp|nvidia|amd|intel|diskgenius_winpe)$')) { $topOk = $true }
        if (-not $topOk) { return 'too shallow' }
    }
    foreach ($p in $script:CleanProtected) { if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' } }
    foreach ($p in $script:CleanProtectedUser) { if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' } }
    if (-not $AllowJunction) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            return ('junction -> ' + ($item.Target | Select-Object -First 1))
        }
    }
    return $null
}

function Set-CleanNote {
    param($Obj, [string]$Name, $Value)
    $pp = $Obj.PSObject.Properties[$Name]
    if ($pp) { $pp.Value = $Value }
    else { $Obj.PSObject.Properties.Add([System.Management.Automation.PSNoteProperty]::new($Name, $Value)) }
}

function Add-CleanRuleDefaults {
    param([object]$Rule)
    if (-not $Rule.PSObject.Properties['category']) { Set-CleanNote $Rule 'category' 'system' }
    if (-not $Rule.PSObject.Properties['risk']) { Set-CleanNote $Rule 'risk' 'safe' }
    if (-not $Rule.PSObject.Properties['enabled']) { Set-CleanNote $Rule 'enabled' $true }
    if (-not $Rule.PSObject.Properties['defaultCheck']) {
        $dc = ([string]$Rule.risk -eq 'safe')
        Set-CleanNote $Rule 'defaultCheck' $dc
    }
    if (-not $Rule.PSObject.Properties['allowJunction']) { Set-CleanNote $Rule 'allowJunction' $false }
    if (-not $Rule.PSObject.Properties['allowOtherDrives']) { Set-CleanNote $Rule 'allowOtherDrives' $false }
    if (-not $Rule.PSObject.Properties['desc'] -or -not $Rule.desc) { Set-CleanNote $Rule 'desc' ([string]$Rule.id) }
    if (-not $Rule.PSObject.Properties['detail']) { Set-CleanNote $Rule 'detail' '' }
    return $Rule
}

function Get-CleanRules {
    param([string]$DefaultFile, [string]$LocalFile, [object]$DefaultObject = $null)
    $rules = New-Object System.Collections.Generic.List[object]
    $index = @{}
    foreach ($f in @($DefaultFile, $LocalFile)) {
        if (-not $f) { continue }
        $isLocal = ($f -eq $LocalFile)
        $obj = $null
        if ((-not $isLocal) -and $null -ne $DefaultObject) {
            $obj = $DefaultObject
        } else {
            if (-not (Test-Path -LiteralPath $f)) { continue }
            $raw = ''
            try { $raw = [System.IO.File]::ReadAllText($f) } catch { continue }
            if (-not $raw) { continue }
            try { $obj = $raw | ConvertFrom-Json } catch { continue }
        }
        $list = @()
        if ($obj -and $obj.PSObject.Properties['rules']) { $list = @($obj.rules) } elseif ($obj) { $list = @($obj) }
        foreach ($r in $list) {
            if (-not $r.id) { continue }
            $r = Add-CleanRuleDefaults -Rule $r
            if ($isLocal -and $index.ContainsKey($r.id)) { $rules[$index[$r.id]] = $r }
            elseif ($index.ContainsKey($r.id)) { continue }
            else { $index[$r.id] = $rules.Count; $rules.Add($r) }
        }
    }
    return $rules
}

function Get-CleanCatalog {
    param([string]$DefaultFile, [string]$LocalFile)
    $cats = @()
    $defaultObj = $null
    if ($DefaultFile -and (Test-Path -LiteralPath $DefaultFile)) {
        try {
            $raw = [System.IO.File]::ReadAllText($DefaultFile)
            $defaultObj = $raw | ConvertFrom-Json
            if ($defaultObj -and $defaultObj.PSObject.Properties['categories']) { $cats = @($defaultObj.categories) }
        } catch { }
    }
    $rules = @(Get-CleanRules -DefaultFile $DefaultFile -LocalFile $LocalFile -DefaultObject $defaultObj)
    return @{ Categories = $cats; Rules = $rules }
}

# Follow reparse points to the real on-disk directory (bounded, cycle-safe).
# Rules that opt in with allowJunction get measured/cleaned at the link target, so a cache
# that was relocated to another drive is still found instead of being skipped as a junction.
function Get-CleanRealPath {
    param([string]$Path)
    $p = $Path
    for ($i = 0; $i -lt 10; $i++) {
        try { $it = Get-Item -LiteralPath $p -Force -ErrorAction Stop } catch { return $p }
        if (-not ($it.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $p }
        $t = ''
        try { $t = [string](@($it.Target) | Select-Object -First 1) } catch { }
        if (-not $t) { return $p }
        if (-not [System.IO.Path]::IsPathRooted($t)) { $t = Join-Path (Split-Path -Parent $p) $t }
        try { $p = [System.IO.Path]::GetFullPath($t) } catch { return $p }
    }
    return $p
}

function Get-CleanRulePathList {
    param([object]$Rule)
    $out = New-Object System.Collections.Generic.List[string]
    if ($Rule.PSObject.Properties['path'] -and $Rule.path) { $out.Add([string]$Rule.path) }
    if ($Rule.PSObject.Properties['paths']) {
        foreach ($p in @($Rule.paths)) { if ($p) { $out.Add([string]$p) } }
    }
    return $out
}

# Expand a rule into the concrete directories it targets (wildcards allowed). Returns @() when nothing matches.
function Resolve-CleanTargets {
    param([object]$Rule)
    $res = New-Object System.Collections.Generic.List[string]
    foreach ($rawPath in @(Get-CleanRulePathList -Rule $Rule)) {
        $path = [Environment]::ExpandEnvironmentVariables([string]$rawPath)
        if (-not $path) { continue }
        if ($path -match '[\*\?]') {
            $dirs = @(Get-ChildItem -Path $path -Directory -Force -ErrorAction SilentlyContinue)
            foreach ($d in $dirs) { $res.Add($d.FullName) }
            continue
        }
        if ($Rule.allowJunction -eq $true) { $res.Add((Get-CleanRealPath -Path $path)) }
        else { $res.Add($path) }
    }
    return @($res)
}

function Get-CleanRuleTargets {
    param([object]$Rule)
    $allowOther = ($Rule.allowOtherDrives -eq $true)
    $allowJunction = ($Rule.allowJunction -eq $true)
    $fileOp = ($Rule.type -eq 'files' -or $Rule.type -eq 'updater-scan')
    $ok = New-Object System.Collections.Generic.List[string]
    foreach ($t in (Resolve-CleanTargets -Rule $Rule)) {
        $reason = Test-CleanTargetSafe -Path $t -AllowOtherDrive $allowOther -AllowJunction $allowJunction -FileOp $fileOp
        if ($null -eq $reason) { $ok.Add($t) }
    }
    return $ok
}

# Human readable target list for the GUI details panel.
function Get-CleanRuleTargetInfo {
    param([object]$Rule)
    $out = New-Object System.Collections.Generic.List[object]
    $type = [string]$Rule.type
    if ($type -eq 'raw-dir') {
        foreach ($t in @(Get-CleanRawDirTargets -Rule $Rule)) {
            $out.Add([pscustomobject]@{ Path = $t; Ok = $true; Reason = '' })
        }
        return $out
    }
    if ($type -eq 'recyclebin') {
        $p = Get-CleanRecyclePath -Rule $Rule
        $out.Add([pscustomobject]@{ Path = $p; Ok = (Test-Path -LiteralPath $p); Reason = '' })
        return $out
    }
    if ($type -eq 'eventlogs' -or $type -eq 'restorepoints' -or $type -eq 'flushdns' -or $type -eq 'reg-mru' -or $type -eq 'driverstore' -or $type -eq 'dism') {
        $out.Add([pscustomobject]@{ Path = ('[' + $type + ']'); Ok = $true; Reason = '' })
        return $out
    }
    $allowOther = ($Rule.allowOtherDrives -eq $true)
    $allowJunction = ($Rule.allowJunction -eq $true)
    $fileOp = ($Rule.type -eq 'files' -or $Rule.type -eq 'updater-scan')
    foreach ($t in @(Resolve-CleanTargets -Rule $Rule)) {
        $reason = Test-CleanTargetSafe -Path $t -AllowOtherDrive $allowOther -AllowJunction $allowJunction -FileOp $fileOp
        if ($reason -eq 'missing') { continue }
        $out.Add([pscustomobject]@{ Path = $t; Ok = ($null -eq $reason); Reason = [string]$reason })
    }
    return $out
}

# ------------------------------------------------------------------ special rule helpers

function Test-CleanRawDirAllowed {
    param([string]$Path)
    $leaf = Split-Path -Leaf $Path
    if ($leaf -match '^(?i)(windows\.old(\.\d+)?|\$windows\.~bt|\$windows\.~ws|\$sysreset)$') { return $true }
    return $false
}

# raw-dir: explicit whitelist of OS leftovers that live too close to the drive root for
# the generic depth check (Windows.old, $WINDOWS.~BT / ~WS, $SysReset).
function Get-CleanRawDirTargets {
    param([object]$Rule)
    $out = New-Object System.Collections.Generic.List[string]
    foreach ($raw in @(Get-CleanRulePathList -Rule $Rule)) {
        $p = [Environment]::ExpandEnvironmentVariables([string]$raw)
        if (-not $p) { continue }
        if ($p -match '[\*\?]') {
            foreach ($d in @(Get-ChildItem -Path $p -Directory -Force -ErrorAction SilentlyContinue)) {
                if (Test-CleanRawDirAllowed -Path $d.FullName) { $out.Add($d.FullName) }
            }
        } elseif (Test-Path -LiteralPath $p) {
            if (Test-CleanRawDirAllowed -Path $p) { $out.Add($p) }
        }
    }
    return $out
}

function Remove-CleanTree {
    param([string]$Path)
    Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $Path) {
        try { $null = & takeown.exe /F $Path /R /D Y 2>$null } catch { }
        try { $null = & icacls.exe $Path /grant '*S-1-5-32-544:(OI)(CI)F' /T /C /Q 2>$null } catch { }
        Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-CleanRecyclePath {
    param([object]$Rule)
    $p = ''
    if ($Rule -and $Rule.PSObject.Properties['path'] -and $Rule.path) { $p = [Environment]::ExpandEnvironmentVariables([string]$Rule.path) }
    if (-not $p) { $p = 'C:\$Recycle.Bin' }
    return $p
}

function Get-CleanEventLogMB {
    $dir = Join-Path $env:WINDIR 'System32\winevt\Logs'
    $b = 0.0
    try {
        foreach ($f in [System.IO.Directory]::GetFiles($dir, '*.evtx')) {
            try { $b += ([System.IO.FileInfo]::new($f)).Length } catch { }
        }
    } catch { }
    return [math]::Round($b / 1MB, 1)
}

function Get-CleanShadowBytes {
    $sum = 0.0
    try {
        foreach ($s in @(Get-CimInstance Win32_ShadowStorage -ErrorAction SilentlyContinue)) { $sum += [double]$s.UsedSpace }
    } catch { }
    return [math]::Round($sum / 1MB, 1)
}

# Old driver packages in the DriverStore that are not bound to any current device.
# Parsing only relies on the latin oemNN.inf / *.inf tokens, so it works on any UI language.
function Get-CleanDriverStoreInfo {
    $res = @{ Unused = @(); MB = 0.0; Known = $false }
    try {
        $lines = @(& pnputil.exe /enum-drivers 2>$null)
        if (-not $lines -or $lines.Count -eq 0) { return $res }
        $usedInf = @{}
        try {
            foreach ($d in @(Get-CimInstance Win32_PnPSignedDriver -ErrorAction SilentlyContinue)) {
                if ($d.InfName) { $usedInf[([string]$d.InfName).ToLowerInvariant()] = $true }
            }
        } catch { }
        $blocks = New-Object System.Collections.Generic.List[object]
        $cur = $null
        foreach ($ln in $lines) {
            $t = ([string]$ln).Trim()
            if ($t -match '\b(oem\d+\.inf)\b') {
                $cur = [pscustomobject]@{ Pub = $Matches[1].ToLowerInvariant(); Orig = '' }
                $blocks.Add($cur)
                continue
            }
            if ($cur -and -not $cur.Orig -and $t -match '\b([A-Za-z0-9_.\-]+\.inf)\b') {
                $nm = $Matches[1].ToLowerInvariant()
                if ($nm -notmatch '^oem\d+\.inf$') { $cur.Orig = $nm }
            }
        }
        if ($blocks.Count -eq 0) { return $res }
        $res.Known = $true
        $unused = New-Object System.Collections.Generic.List[object]
        $tot = 0.0
        $repo = Join-Path $env:WINDIR 'System32\DriverStore\FileRepository'
        foreach ($b in $blocks) {
            if ($usedInf.ContainsKey($b.Pub)) { continue }
            $mb = 0.0
            if ($b.Orig) {
                $base = $b.Orig -replace '\.inf$', ''
                try {
                    foreach ($d in @(Get-ChildItem -LiteralPath $repo -Directory -Force -Filter ($base + '.inf*') -ErrorAction SilentlyContinue)) {
                        if ($d.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                        $bytes = Get-CleanBytes $d.FullName
                        if ($bytes -gt 0) { $mb += $bytes / 1MB }
                    }
                } catch { }
            }
            $unused.Add([pscustomobject]@{ Pub = $b.Pub; Orig = $b.Orig; MB = [math]::Round($mb, 1) })
            $tot += $mb
        }
        $res.Unused = @($unused)
        $res.MB = [math]::Round($tot, 1)
    } catch { }
    return $res
}

function Clear-CleanMru {
    $keys = @(
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\LastVisitedPidlMRU',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU',
        'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\CIDSizeMRU'
    )
    foreach ($k in $keys) {
        if (-not (Test-Path -LiteralPath $k)) { continue }
        try {
            $item = Get-Item -LiteralPath $k -ErrorAction Stop
            foreach ($vn in @($item.GetValueNames())) {
                if ($vn -and $vn -ne '(default)') { Remove-ItemProperty -LiteralPath $k -Name $vn -ErrorAction SilentlyContinue }
            }
            foreach ($sk in @(Get-ChildItem -LiteralPath $k -ErrorAction SilentlyContinue)) {
                Remove-Item -LiteralPath $sk.PSPath -Recurse -Force -ErrorAction SilentlyContinue
            }
        } catch { }
    }
}

# ------------------------------------------------------------------ measure / clean

function Measure-CleanRule {
    param([object]$Rule)
    $type = [string]$Rule.type
    if ($type -eq 'dism') { return @{ MB = 0; Known = $false } }
    if ($type -eq 'recyclebin') {
        $p = Get-CleanRecyclePath -Rule $Rule
        $b = Get-CleanBytes $p
        if ($b -lt 0) { $b = 0 }
        return @{ MB = [math]::Round($b / 1MB, 1); Known = $true }
    }
    if ($type -eq 'raw-dir') {
        $tot = 0.0
        foreach ($t in @(Get-CleanRawDirTargets -Rule $Rule)) {
            $b = Get-CleanBytes $t
            if ($b -gt 0) { $tot += $b }
        }
        return @{ MB = [math]::Round($tot / 1MB, 1); Known = $true }
    }
    if ($type -eq 'eventlogs') { return @{ MB = (Get-CleanEventLogMB); Known = $true } }
    if ($type -eq 'restorepoints') { return @{ MB = (Get-CleanShadowBytes); Known = $true } }
    if ($type -eq 'driverstore') {
        $info = Get-CleanDriverStoreInfo
        return @{ MB = [math]::Round($info.MB, 1); Known = [bool]$info.Known }
    }
    if ($type -eq 'flushdns' -or $type -eq 'reg-mru') { return @{ MB = 0; Known = $false } }
    if ($type -eq 'updater-scan') {
        $tot = 0.0
        $pat = '-updater$'
        if ($Rule.pattern) { $pat = [string]$Rule.pattern }
        foreach ($d in (Get-CleanRuleTargets -Rule $Rule)) {
            foreach ($u in @(Get-ChildItem -LiteralPath $d -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $pat })) {
                $b = Get-CleanBytes $u.FullName
                if ($b -gt 0) { $tot += $b }
            }
        }
        return @{ MB = [math]::Round($tot / 1MB, 1); Known = $true }
    }
    $tot = 0.0
    foreach ($t in (Get-CleanRuleTargets -Rule $Rule)) {
        if ($type -eq 'files') {
            $flt = [string]$Rule.filter
            if (-not $flt -or $flt -eq '*' -or $flt -eq '*.*') { continue }
            $rec = ($Rule.recurse -eq $true)
            $fs = @(Get-CleanFilesFast -Root $t -Filter $flt -Recurse $rec)
            if ($fs.Count -gt 0) { $tot += ($fs | Measure-Object Length -Sum).Sum }
        } elseif ($type -eq 'keepnewest') {
            $keep = 1
            if ($Rule.keep) { $keep = [int]$Rule.keep }
            $kids = @(Get-ChildItem -LiteralPath $t -Force -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -Skip $keep)
            foreach ($k in $kids) { $b = Get-CleanBytes $k.FullName; if ($b -gt 0) { $tot += $b } }
        } else {
            $b = Get-CleanBytes $t
            if ($b -gt 0) { $tot += $b }
        }
    }
    return @{ MB = [math]::Round($tot / 1MB, 1); Known = $true }
}

function Invoke-CleanAction {
    param([string]$Dir, [string]$Type, [string]$Filter, [bool]$Recurse, [int]$Keep)
    $result = @{ Freed = 0.0; Locked = 0 }
    if ($Type -eq 'files') {
        $fs = @(Get-CleanFilesFast -Root $Dir -Filter $Filter -Recurse $Recurse)
        $before = 0
        if ($fs.Count -gt 0) { $before = ($fs | Measure-Object Length -Sum).Sum }
        foreach ($f in $fs) {
            Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $f.FullName) { $result.Locked++ }
        }
        $result.Freed = $before
        return $result
    }
    if ($Type -eq 'keepnewest') {
        $kids = @(Get-ChildItem -LiteralPath $Dir -Force -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
        if ($kids.Count -le $Keep) { return $result }
        $before = 0
        foreach ($k in @($kids | Select-Object -Skip $Keep)) { $b = Get-CleanBytes $k.FullName; if ($b -gt 0) { $before += $b } }
        foreach ($k in @($kids | Select-Object -Skip $Keep)) { Remove-Item -LiteralPath $k.FullName -Recurse -Force -ErrorAction SilentlyContinue }
        $result.Freed = $before
        return $result
    }
    if ($Type -eq 'delete') {
        $before = Get-CleanBytes $Dir
        if ($before -le 0) { return $result }
        Remove-Item -LiteralPath $Dir -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $Dir) {
            $after = Get-CleanBytes $Dir
            if ($after -lt 0) { $after = 0 }
            $result.Freed = $before - $after
            $result.Locked = 1
        } else {
            $result.Freed = $before
        }
        return $result
    }
    # default: clear contents
    $before = Get-CleanBytes $Dir
    if ($before -le 0) { return $result }
    $locked = 0
    foreach ($i in @(Get-ChildItem -LiteralPath $Dir -Force -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $i.FullName -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $i.FullName) { $locked++ }
    }
    if ($locked -eq 0) {
        $result.Freed = $before
    } else {
        $after = Get-CleanBytes $Dir
        if ($after -lt 0) { $after = 0 }
        $result.Freed = $before - $after
        $result.Locked = $locked
    }
    return $result
}

# Runs one rule. Returns @{ Label; FreedMB; Locked; Skipped; Note }
function Invoke-CleanRule {
    param([object]$Rule, [bool]$Apply = $false, [scriptblock]$OnProgress = $null)
    $label = [string]$Rule.desc
    if (-not $label) { $label = [string]$Rule.id }
    $out = @{ Label = $label; FreedMB = 0.0; Locked = 0; Skipped = 0; Note = '' }
    $type = [string]$Rule.type

    if ($type -eq 'dism') {
        if ($OnProgress) { & $OnProgress $label 0 }
        if ($Apply) {
            $cmd = 'dism /Online /Cleanup-Image /StartComponentCleanup'
            if ($Rule.resetbase -eq $true) { $cmd = $cmd + ' /ResetBase' }
            $null = & cmd /c $cmd 2>&1
        }
        return $out
    }
    if ($type -eq 'recyclebin') {
        $rp = Get-CleanRecyclePath -Rule $Rule
        $b = Get-CleanBytes $rp
        if ($b -lt 0) { $b = 0 }
        if ($OnProgress) { & $OnProgress $label ([math]::Round($b / 1MB, 1)) }
        if ($Apply -and $b -gt 0) {
            $dl = $rp.Substring(0, 1)
            try { Clear-RecycleBin -DriveLetter $dl -Force -ErrorAction SilentlyContinue } catch { }
            $out.FreedMB = [math]::Round($b / 1MB, 1)
        }
        return $out
    }
    if ($type -eq 'raw-dir') {
        $targets = @(Get-CleanRawDirTargets -Rule $Rule)
        $tot = 0.0
        foreach ($t in $targets) { $b = Get-CleanBytes $t; if ($b -gt 0) { $tot += $b } }
        if ($Apply) {
            $freed = 0.0
            foreach ($t in $targets) {
                $before = Get-CleanBytes $t
                if ($before -le 0) { continue }
                Remove-CleanTree -Path $t
                if (Test-Path -LiteralPath $t) {
                    $after = Get-CleanBytes $t
                    if ($after -lt 0) { $after = 0 }
                    $freed += ($before - $after)
                    $out.Locked++
                } else { $freed += $before }
            }
            $out.FreedMB = [math]::Round($freed / 1MB, 1)
        } else { $out.FreedMB = [math]::Round($tot / 1MB, 1) }
        if ($OnProgress) { & $OnProgress $label $out.FreedMB }
        return $out
    }
    if ($type -eq 'eventlogs') {
        $b = Get-CleanEventLogMB
        if ($OnProgress) { & $OnProgress $label $b }
        if ($Apply) {
            try {
                $logs = @(Get-WinEvent -ListLog * -ErrorAction SilentlyContinue | Where-Object { $_.RecordCount -gt 0 })
                foreach ($l in $logs) {
                    try { & wevtutil.exe cl ([string]$l.LogName) 2>$null | Out-Null } catch { }
                }
            } catch { }
            $out.FreedMB = $b
        } else { $out.FreedMB = $b }
        return $out
    }
    if ($type -eq 'restorepoints') {
        $b = Get-CleanShadowBytes
        if ($OnProgress) { & $OnProgress $label $b }
        if ($Apply -and $b -gt 0) {
            try { & vssadmin.exe delete shadows ('/for=' + $script:CleanAllowedDrive) /all /quiet 2>$null | Out-Null } catch { }
            $out.FreedMB = $b
        } else { $out.FreedMB = $b }
        return $out
    }
    if ($type -eq 'flushdns') {
        if ($Apply) { try { & ipconfig.exe /flushdns 2>$null | Out-Null } catch { } }
        return $out
    }
    if ($type -eq 'reg-mru') {
        if ($Apply) { Clear-CleanMru }
        return $out
    }
    if ($type -eq 'driverstore') {
        $info = Get-CleanDriverStoreInfo
        if ($OnProgress) { & $OnProgress $label ([math]::Round($info.MB, 1)) }
        if (-not $Apply) { $out.FreedMB = [math]::Round($info.MB, 1); return $out }
        foreach ($u in @($info.Unused)) {
            try { & pnputil.exe /delete-driver ([string]$u.Pub) /force 2>$null | Out-Null } catch { }
        }
        $after = Get-CleanDriverStoreInfo
        $out.FreedMB = [math]::Round([math]::Max(0.0, $info.MB - $after.MB), 1)
        return $out
    }

    $allowOther = ($Rule.allowOtherDrives -eq $true)
    $allowJunction = ($Rule.allowJunction -eq $true)
    $fileOp = ($Rule.type -eq 'files' -or $Rule.type -eq 'updater-scan')
    $targets = @(Resolve-CleanTargets -Rule $Rule)
    if ($targets.Count -eq 0) { $out.Skipped = 1; $out.Note = 'no path'; return $out }

    $wasMB = 0.0
    $freed = 0.0
    $locked = 0
    foreach ($t in $targets) {
        $reason = Test-CleanTargetSafe -Path $t -AllowOtherDrive $allowOther -AllowJunction $allowJunction -FileOp $fileOp
        if ($reason) {
            if ($reason -ne 'missing') { $out.Note = $reason }
            $out.Skipped++
            continue
        }
        if ($Rule.type -eq 'updater-scan') {
            $pat = '-updater$'
            if ($Rule.pattern) { $pat = [string]$Rule.pattern }
            foreach ($u in @(Get-ChildItem -LiteralPath $t -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $pat })) {
                $r2 = Test-CleanTargetSafe -Path $u.FullName -AllowOtherDrive $allowOther -AllowJunction $allowJunction
                if ($r2) { continue }
                $before = Get-CleanBytes $u.FullName
                if ($before -le 0) { continue }
                if ($Apply) {
                    Remove-Item -LiteralPath $u.FullName -Recurse -Force -ErrorAction SilentlyContinue
                    if (Test-Path -LiteralPath $u.FullName) { $after = Get-CleanBytes $u.FullName; if ($after -lt 0) { $after = 0 }; $freed += $before - $after; $locked++ }
                    else { $freed += $before }
                } else {
                    $wasMB += $before / 1MB
                }
            }
            continue
        }
        $before1 = 0
        if ($Rule.type -eq 'files') {
            $flt = [string]$Rule.filter
            if (-not $flt -or $flt -eq '*' -or $flt -eq '*.*') { $out.Note = 'unsafe filter'; $out.Skipped++; continue }
            $rec = ($Rule.recurse -eq $true)
            $fs = @(Get-CleanFilesFast -Root $t -Filter $flt -Recurse $rec)
            if ($fs.Count -gt 0) { $before1 = ($fs | Measure-Object Length -Sum).Sum }
        } else {
            $b = Get-CleanBytes $t
            if ($b -gt 0) { $before1 = $b }
        }
        if ($before1 -le 0) { continue }
        $wasMB += $before1 / 1MB
        if ($Apply) {
            $keep = 1
            if ($Rule.keep) { $keep = [int]$Rule.keep }
            $r3 = Invoke-CleanAction -Dir $t -Type ([string]$Rule.type) -Filter ([string]$Rule.filter) -Recurse ($Rule.recurse -eq $true) -Keep $keep
            $freed += $r3.Freed
            $locked += $r3.Locked
        }
    }
    if ($Apply) { $out.FreedMB = [math]::Round($freed / 1MB, 1) }
    else { $out.FreedMB = [math]::Round($wasMB, 1) }
    $out.Locked = $locked
    if ($OnProgress) { & $OnProgress $label $out.FreedMB }
    return $out
}

# ---------------------------------------------------------------- directory relocation
# Copy -> verify -> rename -> junction, with merge support. -Apply is required to touch anything.
# Used by the shader cache page and by per-software data migration.
function Move-CleanDirectory {
    param([string]$Source, [string]$Target, [switch]$Apply, [switch]$Merge, [string]$Label = '')
    $r = [pscustomobject]@{ Label = $Label; Source = $Source; Target = $Target; Status = 'skipped'; Message = ''; MB = 0.0 }
    if (-not $Source -or -not $Target) { $r.Message = 'missing path'; return $r }
    $src = $Source.TrimEnd('\')
    $dst = $Target.TrimEnd('\')
    if ($src -ieq $dst) { $r.Message = 'source equals target'; return $r }
    if ($dst.StartsWith($src + '\', [System.StringComparison]::OrdinalIgnoreCase)) { $r.Message = 'target is inside source'; return $r }
    $reason = Test-CleanTargetSafe -Path $src -AllowOtherDrive $true -AllowJunction $true -FileOp $false
    if ($reason) { $r.Status = 'failed'; $r.Message = $reason; return $r }

    $it = Get-Item -LiteralPath $src -Force
    $copyFrom = $src
    $wasLink = $false
    $oldTarget = ''
    if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        $wasLink = $true
        try { $oldTarget = [string](@($it.Target) | Select-Object -First 1) } catch { }
        if ($oldTarget -and ($oldTarget.TrimEnd('\') -ieq $dst)) { $r.Status = 'already'; $r.Message = $oldTarget; return $r }
        if ($oldTarget) { $copyFrom = $oldTarget }
    }
    $leaf = Split-Path -Leaf $src
    if (-not $leaf) { $r.Message = 'bad source'; return $r }
    $r.MB = [math]::Round((Get-CleanBytes $copyFrom) / 1MB, 1)
    if (-not $Apply) { $r.Status = 'would'; return $r }
    if (-not (Test-Path -LiteralPath $copyFrom)) { $r.Status = 'failed'; $r.Message = ('current location is missing: ' + $copyFrom); return $r }

    $parent = Split-Path -Parent $dst
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
    $dstHasContent = $false
    $dstFilesBefore = 0
    $dstExisted = Test-Path -LiteralPath $dst
    if ($dstExisted) {
        $probe = @(Get-ChildItem -LiteralPath $dst -Force -ErrorAction SilentlyContinue)
        if ($probe.Count -gt 0) {
            $dstHasContent = $true
            $dstFilesBefore = @(Get-ChildItem -LiteralPath $dst -Force -Recurse -File -ErrorAction SilentlyContinue).Count
            if (-not $Merge) {
                $r.Status = 'failed'
                $r.Message = ('target already has content (' + $dstFilesBefore + ' files) - enable merge')
                return $r
            }
        }
    }
    $rc = -1
    try {
        if ($dstHasContent) {
            # keep the newer copy of any file present on both sides; cache files are regenerable
            $null = & "$env:WINDIR\System32\robocopy.exe" $copyFrom $dst /E /XO /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /NFL /NDL /NJH /NJS /NP
        } else {
            $null = & "$env:WINDIR\System32\robocopy.exe" $copyFrom $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /NFL /NDL /NJH /NJS /NP
        }
        $rc = [int]$LASTEXITCODE
    } catch { $rc = -1 }
    if ($rc -lt 0) {
        if (-not $dstExisted) { Remove-Item -LiteralPath $dst -Recurse -Force -ErrorAction SilentlyContinue }
        $r.Status = 'failed'; $r.Message = 'could not start robocopy or it did not finish'; return $r
    }
    if ($rc -ge 8) {
        if (-not $dstExisted) { Remove-Item -LiteralPath $dst -Recurse -Force -ErrorAction SilentlyContinue }
        $tail = ''
        if ($dstHasContent) { $tail = '; existing target was left in place' }
        $r.Status = 'failed'; $r.Message = ('copy failed (robocopy ' + $rc + ') - files are in use' + $tail); return $r
    }

    if ($dstHasContent) {
        # merging: every source file must now exist in the target with the same size
        $root = $copyFrom.TrimEnd('\')
        $checked = 0
        $bad = 0
        foreach ($f in @(Get-CleanFilesFast -Root $root -Filter '*' -Recurse $true)) {
            $checked++
            $rel = $f.FullName.Substring($root.Length).TrimStart('\')
            $tgtFile = Join-Path $dst $rel
            $fi = $null
            try { $fi = [System.IO.FileInfo]::new($tgtFile) } catch { }
            if (-not $fi -or -not $fi.Exists -or $fi.Length -ne $f.Length) { $bad++ }
        }
        $badTol = [math]::Max(3, [int]($checked * 0.01))
        if ($bad -gt $badTol) {
            $r.Status = 'failed'; $r.Message = ('merge incomplete (' + $bad + '/' + $checked + ' files missing in target)'); return $r
        }
    } else {
        $srcMB = [math]::Round((Get-CleanBytes $copyFrom) / 1MB, 1)
        $dstMB = [math]::Round((Get-CleanBytes $dst) / 1MB, 1)
        $tol = [math]::Max(2.0, $srcMB * 0.02)
        if ([math]::Abs($srcMB - $dstMB) -gt $tol) {
            if (-not $dstExisted) { Remove-Item -LiteralPath $dst -Recurse -Force -ErrorAction SilentlyContinue }
            $r.Status = 'failed'; $r.Message = ('copy incomplete (' + $srcMB + ' vs ' + $dstMB + ' MB)'); return $r
        }
    }

    if ($wasLink) {
        try { [System.IO.Directory]::Delete($src, $false) } catch {
            $r.Status = 'failed'; $r.Message = ('cannot drop old junction: ' + $_.Exception.Message); return $r
        }
        try {
            $null = New-Item -ItemType Junction -Path $src -Target $dst -ErrorAction Stop
        } catch {
            try { $null = New-Item -ItemType Junction -Path $src -Target $oldTarget -ErrorAction Stop } catch { }
            $r.Status = 'failed'; $r.Message = ('junction failed: ' + $_.Exception.Message); return $r
        }
        $ok = $false
        try {
            Set-Content -LiteralPath (Join-Path $src '.cleanc-probe') -Value 'ok' -Encoding ASCII
            $ok = Test-Path -LiteralPath (Join-Path $dst '.cleanc-probe')
        } catch { }
        Remove-Item -LiteralPath (Join-Path $src '.cleanc-probe') -Force -ErrorAction SilentlyContinue
        if (-not $ok) {
            try { [System.IO.Directory]::Delete($src, $false) } catch { }
            try { $null = New-Item -ItemType Junction -Path $src -Target $oldTarget -ErrorAction Stop } catch { }
            $r.Status = 'failed'; $r.Message = 'junction is not writable'; return $r
        }
        $extra = ''
        if ($dstHasContent) {
            $dstFilesAfter = @(Get-ChildItem -LiteralPath $dst -Force -Recurse -File -ErrorAction SilentlyContinue).Count
            $extra = '  (merged ' + [math]::Max(0, $dstFilesAfter - $dstFilesBefore) + ' files)'
        }
        $r.Status = 'moved'; $r.Message = ($dst + $extra + '  (old copy kept at ' + $oldTarget + ')')
        return $r
    }

    $bakName = $leaf + '.bak-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $bak = Join-Path (Split-Path -Parent $src) $bakName
    $renamed = $false
    for ($i = 0; $i -lt 30; $i++) {
        try { Rename-Item -LiteralPath $src -NewName $bakName -ErrorAction Stop; $renamed = $true; break } catch { Start-Sleep -Milliseconds 20 }
    }
    if (-not $renamed) {
        $r.Status = 'failed'; $r.Message = 'folder is in use - close the app (or games/driver panel), then retry'; return $r
    }
    try {
        $null = New-Item -ItemType Junction -Path $src -Target $dst -ErrorAction Stop
    } catch {
        $restored = $false
        try { Rename-Item -LiteralPath $bak -NewName $leaf -ErrorAction Stop; $restored = $true } catch { }
        $suffix = ''
        if (-not $restored) { $suffix = '; original folder left at ' + $bak }
        $r.Status = 'failed'; $r.Message = ('junction failed: ' + $_.Exception.Message + $suffix); return $r
    }
    $probeFile = Join-Path $src '.cleanc-probe'
    $ok = $false
    try {
        Set-Content -LiteralPath $probeFile -Value 'ok' -Encoding ASCII
        $ok = Test-Path -LiteralPath (Join-Path $dst '.cleanc-probe')
    } catch { }
    Remove-Item -LiteralPath $probeFile -Force -ErrorAction SilentlyContinue
    if (-not $ok) {
        try { [System.IO.Directory]::Delete($src, $false) } catch { }
        $putBack = $false
        try { Rename-Item -LiteralPath $bak -NewName $leaf -ErrorAction Stop; $putBack = $true } catch { }
        $suffix = ''
        if (-not $putBack) { $suffix = '; original folder left at ' + $bak }
        $r.Status = 'failed'; $r.Message = ('junction is not writable' + $suffix); return $r
    }
    Remove-Item -LiteralPath $bak -Recurse -Force -ErrorAction SilentlyContinue
    $extra = ''
    if ($dstHasContent) {
        $dstFilesAfter = @(Get-ChildItem -LiteralPath $dst -Force -Recurse -File -ErrorAction SilentlyContinue).Count
        $extra = '  (merged ' + [math]::Max(0, $dstFilesAfter - $dstFilesBefore) + ' files)'
    }
    $r.Status = 'moved'; $r.Message = ($dst + $extra)
    return $r
}

function Get-CleanLinkState {
    param([string]$Path)
    $exists = $false; $isLink = $false; $target = ''; $mb = 0.0
    if ($Path -and (Test-Path -LiteralPath $Path)) {
        $exists = $true
        $it = Get-Item -LiteralPath $Path -Force
        if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            $isLink = $true
            try { $target = [string](@($it.Target) | Select-Object -First 1) } catch { }
        }
        $mp = $Path
        if ($isLink -and $target) { $mp = $target }
        $b = Get-CleanBytes $mp
        if ($b -lt 0) { $b = 0 }
        $mb = [math]::Round($b / 1MB, 1)
    }
    return [pscustomobject]@{ Exists = $exists; IsLink = $isLink; Target = $target; MB = $mb }
}

# ---------------------------------------------------------------- shader caches

function Get-CleanShaderItems {
    param([string]$File)
    $out = New-Object System.Collections.Generic.List[object]
    if (-not $File -or -not (Test-Path -LiteralPath $File)) { return $out }
    $raw = ''
    try { $raw = [System.IO.File]::ReadAllText($File) } catch { return $out }
    if (-not $raw) { return $out }
    $obj = $null
    try { $obj = $raw | ConvertFrom-Json } catch { return $out }
    $list = @()
    if ($obj -and $obj.PSObject.Properties['items']) { $list = @($obj.items) } elseif ($obj) { $list = @($obj) }
    foreach ($it in $list) {
        if (-not $it.id) { continue }
        $name = ''
        if ($it.PSObject.Properties['name']) { $name = [string]$it.name }
        if (-not $name -and $it.path) { $name = Split-Path -Leaf ([Environment]::ExpandEnvironmentVariables([string]$it.path)) }
        if (-not $name) { $name = [string]$it.desc }
        $type = ''
        if ($it.PSObject.Properties['type']) { $type = [string]$it.type }
        if (-not $type) { $type = 'clear' }
        $group = ''
        if ($it.PSObject.Properties['group']) { $group = [string]$it.group }
        if (-not $group) { $group = 'game' }
        $item = [pscustomobject]@{
            id = [string]$it.id; name = $name
            desc = $(if ($it.PSObject.Properties['desc']) { [string]$it.desc } else { $name })
            detail = $(if ($it.PSObject.Properties['detail']) { [string]$it.detail } else { '' })
            type = $type
            path = $(if ($it.PSObject.Properties['path']) { [string]$it.path } else { '' })
            filter = $(if ($it.PSObject.Properties['filter']) { [string]$it.filter } else { '' })
            recurse = ($it.recurse -eq $true)
            allowJunction = ($it.allowJunction -eq $true)
            allowOtherDrives = ($it.allowOtherDrives -eq $true)
            migratable = ($it.migratable -eq $true)
            group = $group
            enabled = ($it.enabled -ne $false)
        }
        if ($it.PSObject.Properties['paths']) {
            $item | Add-Member -NotePropertyName paths -NotePropertyValue @($it.paths) -Force
        }
        $out.Add($item)
    }
    return $out
}

function Get-CleanShaderRule {
    param([object]$Item)
    $r = [pscustomobject]@{
        id = ('sh-' + [string]$Item.id); category = 'shader'; type = [string]$Item.type
        path = [string]$Item.path; filter = [string]$Item.filter
        recurse = ($Item.recurse -eq $true); keep = 1
        allowJunction = ($Item.allowJunction -eq $true); allowOtherDrives = ($Item.allowOtherDrives -eq $true)
        desc = [string]$Item.desc; detail = [string]$Item.detail
        risk = 'safe'; enabled = $true; defaultCheck = $false
    }
    if ($Item.PSObject.Properties['paths']) {
        $r | Add-Member -NotePropertyName paths -NotePropertyValue @($Item.paths) -Force
    }
    return $r
}

function Move-CleanShaderItem {
    param([object]$Item, [string]$TargetRoot, [switch]$Apply, [switch]$Merge)
    if (-not $Item -or $Item.migratable -ne $true) {
        return [pscustomobject]@{ Label = 'not migratable'; Source = ''; Target = ''; Status = 'skipped'; Message = 'not migratable'; MB = 0.0 }
    }
    if (-not $TargetRoot) {
        return [pscustomobject]@{ Label = [string]$Item.name; Source = ''; Target = ''; Status = 'failed'; Message = 'no target'; MB = 0.0 }
    }
    $src = [Environment]::ExpandEnvironmentVariables([string]$Item.path)
    $tgt = Join-Path $TargetRoot.TrimEnd('\') ([string]$Item.name)
    return (Move-CleanDirectory -Source $src -Target $tgt -Apply:$Apply -Merge:$Merge -Label ([string]$Item.name))
}

# ---------------------------------------------------------------- software profiles

function Get-CleanProfiles {
    param([string]$File)
    $out = New-Object System.Collections.Generic.List[object]
    if (-not $File -or -not (Test-Path -LiteralPath $File)) { return $out }
    $raw = ''
    try { $raw = [System.IO.File]::ReadAllText($File) } catch { return $out }
    if (-not $raw) { return $out }
    $obj = $null
    try { $obj = $raw | ConvertFrom-Json } catch { return $out }
    $list = @()
    if ($obj -and $obj.PSObject.Properties['profiles']) { $list = @($obj.profiles) } elseif ($obj) { $list = @($obj) }
    foreach ($p in $list) {
        if (-not $p.id) { continue }
        if (-not $p.PSObject.Properties['name']) { Set-CleanNote $p 'name' ([string]$p.id) }
        foreach ($pr in @('match', 'exe', 'notMatch', 'detectPaths', 'chromiumRoots', 'extraClean', 'clean', 'migrate')) {
            if (-not $p.PSObject.Properties[$pr]) { Set-CleanNote $p $pr @() }
        }
        $out.Add($p)
    }
    return $out
}

# Standard Chromium / Electron cache sub-folders below a profile root.
$script:CleanChromiumCaches = @(
    'Cache', 'Code Cache', 'GPUCache', 'GrShaderCache', 'ShaderCache', 'DawnCache',
    'DawnGraphiteCache', 'DawnWebGPUCache', 'Service Worker', 'logs', 'Crashpad', 'crash-reports'
)

function Get-CleanProfileCleanRules {
    param([object]$Profile)
    $out = New-Object System.Collections.Generic.List[object]
    if (-not $Profile) { return $out }
    foreach ($c in @($Profile.extraClean)) {
        if (-not $c) { continue }
        if (-not $c.id) { continue }
        $r = [pscustomobject]@{
            id = ('app-' + [string]$Profile.id + '-' + [string]$c.id)
            category = 'apps'; type = [string]$c.type; path = [string]$c.path
            filter = [string]$c.filter; recurse = ($c.recurse -eq $true); keep = 1
            allowJunction = ($c.allowJunction -eq $true); allowOtherDrives = ($c.allowOtherDrives -eq $true)
            desc = [string]$c.desc; detail = [string]$c.detail
            risk = 'safe'; enabled = $true; defaultCheck = $true
        }
        if ($c.PSObject.Properties['keep'] -and $c.keep) { $r.keep = [int]$c.keep }
        if ($c.PSObject.Properties['paths']) {
            $r | Add-Member -NotePropertyName paths -NotePropertyValue @($c.paths) -Force
        }
        $out.Add($r)
    }
    $i = 0
    $skipC = @()
    if ($Profile.PSObject.Properties['chromiumSkip']) {
        foreach ($sk in @($Profile.chromiumSkip)) { if ($sk) { $skipC += ([string]$sk).ToLowerInvariant() } }
    }
    foreach ($root in @($Profile.chromiumRoots)) {
        if (-not $root) { continue }
        $rr = [Environment]::ExpandEnvironmentVariables([string]$root)
        foreach ($cn in @($script:CleanChromiumCaches)) {
            $i++
            if ($skipC -contains ([string]$cn).ToLowerInvariant()) { continue }
            $r = [pscustomobject]@{
                id = ('app-' + [string]$Profile.id + '-cc' + $i)
                category = 'apps'; type = 'clear'; path = (Join-Path $rr $cn)
                filter = ''; recurse = $false; keep = 1
                allowJunction = $false; allowOtherDrives = $false
                desc = ([string]$Profile.name + ' - ' + $cn)
                detail = ('Chromium/Electron cache: ' + (Join-Path $rr $cn))
                risk = 'safe'; enabled = $true; defaultCheck = $true
            }
            $out.Add($r)
        }
    }
    return $out
}

function Get-CleanProfileMigrateList {
    param([object]$Profile)
    $out = New-Object System.Collections.Generic.List[object]
    if (-not $Profile) { return $out }
    $seen = @{}
    foreach ($m in @($Profile.migrate)) {
        if (-not $m -or -not $m.path) { continue }
        $p = [Environment]::ExpandEnvironmentVariables([string]$m.path)
        $key = $p.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $nm = ''
        if ($m.PSObject.Properties['name'] -and $m.name) { $nm = [string]$m.name }
        if (-not $nm) { $nm = ([string]$Profile.id + '-' + [string]$m.id) }
        $out.Add([pscustomobject]@{ Id = [string]$m.id; Desc = [string]$m.desc; Path = $p; Name = $nm })
    }
    # concrete Electron/Chromium data roots double as migration candidates
    foreach ($root in @($Profile.chromiumRoots)) {
        if (-not $root) { continue }
        $raw = [string]$root
        if ($raw -match '[\*\?]') { continue }
        $p = [Environment]::ExpandEnvironmentVariables($raw)
        $key = $p.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        if (-not (Test-Path -LiteralPath $p)) { continue }
        $seen[$key] = $true
        $leaf = Split-Path -Leaf $p
        $out.Add([pscustomobject]@{ Id = 'root'; Desc = $leaf; Path = $p; Name = ([string]$Profile.id + '-data') })
    }
    return $out
}

function Get-CleanAppMigrateState {
    param([object]$Profile, [switch]$Measure)
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($m in @(Get-CleanProfileMigrateList -Profile $Profile)) {
        $exists = $false; $isLink = $false; $target = ''; $mb = -1.0
        if ($m.Path -and (Test-Path -LiteralPath $m.Path)) {
            $exists = $true
            $it = Get-Item -LiteralPath $m.Path -Force
            if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                $isLink = $true
                try { $target = [string](@($it.Target) | Select-Object -First 1) } catch { }
            }
            if ($Measure) {
                $mp = $m.Path
                if ($isLink -and $target) { $mp = $target }
                $b = Get-CleanBytes $mp
                if ($b -ge 0) { $mb = [math]::Round($b / 1MB, 1) }
            }
        }
        $out.Add([pscustomobject]@{ Id = $m.Id; Desc = $m.Desc; Path = $m.Path; Name = $m.Name; Exists = $exists; IsLink = $isLink; Target = $target; MB = $mb })
    }
    return $out
}

function Get-CleanInstalledApps {
    param([switch]$IncludeStore)
    $out = New-Object System.Collections.Generic.List[object]
    $seen = @{}
    $keys = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    )
    foreach ($kp in $keys) {
        $items = @()
        try { $items = @(Get-ItemProperty -Path $kp -ErrorAction SilentlyContinue) } catch { }
        foreach ($p in $items) {
            $name = [string]$p.DisplayName
            if (-not $name) { continue }
            $name = ($name -replace '[\x00-\x1f\u200b-\u200f\ufeff]', '').Trim()
            if (-not $name) { continue }
            if ($name.Length -gt 120) { $name = $name.Substring(0, 120) }
            $publisher = ([string]$p.Publisher -replace '[\x00-\x1f\u200b-\u200f\ufeff]', '').Trim()
            $dispVer = ([string]$p.DisplayVersion -replace '[\x00-\x1f\u200b-\u200f\ufeff]', '').Trim()
            if ($p.SystemComponent -eq 1) { continue }
            if ($p.ParentKeyName) { continue }
            $rt = [string]$p.ReleaseType
            if ($rt -match 'Update|Hotfix|Security') { continue }
            if ($name -match '^(KB\d{5,}|Update for |Security Update|Hotfix for )') { continue }
            $loc = [string]$p.InstallLocation
            if ($loc) {
                $loc = ($loc -replace '[\x00-\x1f]', '').Trim().Trim('"').Trim('\')
                if ($loc.Length -lt 3 -or $loc -notmatch '^[A-Za-z]:\\') { $loc = '' }
            }
            # DisplayIcon is often '"C:\path\app.exe",0' or 'C:\path\app.exe,-123'; registry values
            # can also carry stray control characters, so sanitise before using it as a path.
            $iconRaw = [string]$p.DisplayIcon
            $icon = ''
            if ($iconRaw) {
                $iconRaw = ($iconRaw -replace '[\x00-\x1f]', '').Trim()
                if ($iconRaw.StartsWith('"')) {
                    $endQ = $iconRaw.IndexOf('"', 1)
                    if ($endQ -gt 1) { $icon = $iconRaw.Substring(1, $endQ - 1) }
                    else { $icon = $iconRaw.Trim('"') }
                } else {
                    $ci = $iconRaw.LastIndexOf(',')
                    if ($ci -gt 0 -and $iconRaw.Substring($ci + 1) -match '^\s*-?\d+\s*$') {
                        $icon = $iconRaw.Substring(0, $ci)
                    } else {
                        $icon = $iconRaw
                    }
                }
                $icon = $icon.Trim().Trim('"')
                if ($icon) {
                    $okIcon = $false
                    try { $okIcon = Test-Path -LiteralPath $icon -ErrorAction Stop } catch { $okIcon = $false }
                    if (-not $okIcon) { $icon = '' }
                }
            }
            $key = ($name + '|' + $dispVer + '|' + $loc).ToLowerInvariant()
            if ($seen.ContainsKey($key)) { continue }
            $seen[$key] = $true
            $sz = 0.0
            try { if ($p.EstimatedSize) { $sz = [math]::Round([double]$p.EstimatedSize / 1024, 1) } } catch { }
            $out.Add([pscustomobject]@{
                    Id = $key; Name = $name; Version = $dispVer; Publisher = $publisher
                    InstallLocation = $loc; IconPath = $icon
                    UninstallString = [string]$p.UninstallString; QuietUninstallString = [string]$p.QuietUninstallString
                    InstallDate = [string]$p.InstallDate; SizeMB = $sz; Source = 'registry'; Profile = $null
                })
        }
    }
    if ($IncludeStore) {
        try {
            foreach ($pkg in @(Get-AppxPackage -ErrorAction SilentlyContinue)) {
                $loc = [string]$pkg.InstallLocation
                if (-not $loc) { continue }
                $nm = [string]$pkg.Name
                $key = ('store|' + $nm + '|' + [string]$pkg.Version).ToLowerInvariant()
                if ($seen.ContainsKey($key)) { continue }
                $seen[$key] = $true
                $out.Add([pscustomobject]@{
                        Id = $key; Name = $nm; Version = [string]$pkg.Version; Publisher = [string]$pkg.Publisher
                        InstallLocation = $loc; IconPath = ''
                        UninstallString = ''; QuietUninstallString = ''
                        InstallDate = ''; SizeMB = 0.0; Source = 'store'; Profile = $null
                    })
            }
        } catch { }
    }
    return $out
}

function Get-CleanAppHaystack {
    param([object]$App)
    $parts = @([string]$App.Name, [string]$App.Publisher, [string]$App.InstallLocation, [string]$App.IconPath, [string]$App.UninstallString)
    return (($parts -join ' | ').ToLowerInvariant())
}

function Find-CleanProfile {
    param([object]$App, [object[]]$Profiles)
    if (-not $App -or -not $Profiles) { return $null }
    $hay = Get-CleanAppHaystack -App $App
    $exe = ''
    if ($App.IconPath) {
        try { $exe = [System.IO.Path]::GetFileName([string]$App.IconPath).ToLowerInvariant() } catch { }
    }
    foreach ($p in $Profiles) {
        $blocked = $false
        foreach ($n in @($p.notMatch)) {
            if ($n -and $hay.Contains(([string]$n).ToLowerInvariant())) { $blocked = $true; break }
        }
        if ($blocked) { continue }
        $es = @($p.exe)
        if ($exe -and $es -and ($es -contains $exe)) { return $p }
        foreach ($m in @($p.match)) {
            if ($m -and $hay.Contains(([string]$m).ToLowerInvariant())) { return $p }
        }
    }
    return $null
}

function Get-CleanSoftwareList {
    param([object[]]$Profiles, [switch]$IncludeStore)
    $apps = @(Get-CleanInstalledApps -IncludeStore:$IncludeStore)
    $used = @{}
    foreach ($a in $apps) {
        $p = Find-CleanProfile -App $a -Profiles $Profiles
        if ($p) {
            $a.Profile = $p
            $used[([string]$p.id).ToLowerInvariant()] = $true
        }
    }
    foreach ($p in @($Profiles)) {
        if ($used.ContainsKey(([string]$p.id).ToLowerInvariant())) { continue }
        $hit = ''
        foreach ($d in @($p.detectPaths)) {
            if (-not $d) { continue }
            $ex = [Environment]::ExpandEnvironmentVariables([string]$d)
            if ($ex -and (Test-Path -LiteralPath $ex)) { $hit = $ex; break }
        }
        if (-not $hit) { continue }
        $apps += [pscustomobject]@{
            Id = ('detect|' + [string]$p.id); Name = [string]$p.name; Version = ''; Publisher = ''
            InstallLocation = $hit; IconPath = ''; UninstallString = ''; QuietUninstallString = ''
            InstallDate = ''; SizeMB = 0.0; Source = 'detect'; Profile = $p
        }
    }
    return $apps
}

# Heuristic profile for software we have no hand-written profile for: match AppData /
# Documents folder names against the product name, then offer cache sub-folders to clean
# and the matched data folder to migrate. Returns @{ Dirs; CleanRules; MigrateDirs }.
function Get-CleanGenericAppInfo {
    param([object]$App)
    $clean = New-Object System.Collections.Generic.List[object]
    $migrate = New-Object System.Collections.Generic.List[object]
    $dirs = New-Object System.Collections.Generic.List[string]
    $empty = @{ Dirs = @(); CleanRules = @(); MigrateDirs = @() }
    if (-not $App) { return $empty }
    $name = [string]$App.Name
    if (-not $name) { return $empty }
    $tokens = @()
    try {
        foreach ($m in [regex]::Matches($name, '[\p{L}\p{N}]+')) {
            $t = $m.Value.ToLowerInvariant()
            if ($t.Length -lt 2) { continue }
            if ($t -match '^[a-z0-9]+$' -and $t.Length -lt 4) { continue }
            if ($tokens -notcontains $t) { $tokens += $t }
        }
    } catch { }
    if ($tokens.Count -eq 0) { return $empty }
    $roots = @($env:APPDATA, $env:LOCALAPPDATA, $env:PROGRAMDATA, (Join-Path $env:USERPROFILE 'Documents'))
    $skip = @('microsoft', 'packages', 'temp', 'programs', 'common files', 'windows', 'google', 'mozilla', 'nvidia', 'amd', 'intel', 'steam', 'epic games', 'application data', 'backup', 'cache', 'local', 'roaming')
    $seen = @{}
    $cacheRx = '^(cache|caches|code cache|gpucache|gpu_cache|shadercache|grshadercache|dawncache|cachestorage|service worker|crashpad|crashdumps|logs?|temp|tmp|mediasdk_log|htmlcache|webcache|filesystemcache)$'
    foreach ($root in $roots) {
        if (-not $root -or -not (Test-Path -LiteralPath $root)) { continue }
        $children = @()
        try { $children = @(Get-ChildItem -LiteralPath $root -Directory -Force -ErrorAction SilentlyContinue) } catch { }
        foreach ($d in $children) {
            $dn = $d.Name.ToLowerInvariant()
            if ($skip -contains $dn) { continue }
            if ($d.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            $hit = $false
            foreach ($t in $tokens) {
                if ($dn.Contains($t)) { $hit = $true; break }
                if ($dn.Length -ge 4 -and $t.Length -ge 4 -and $t.Contains($dn)) { $hit = $true; break }
            }
            if (-not $hit) { continue }
            $full = $d.FullName
            $fk = $full.ToLowerInvariant()
            if ($seen.ContainsKey($fk)) { continue }
            $seen[$fk] = $true
            $dirs.Add($full)
            $isProgramData = $false
            if ($env:PROGRAMDATA -and $fk.StartsWith($env:PROGRAMDATA.ToLowerInvariant())) { $isProgramData = $true }
            if (-not $isProgramData) {
                $migrate.Add([pscustomobject]@{ Id = 'dir'; Desc = $d.Name; Path = $full; Name = ($dn + '-data') })
            }
            $kids = @()
            try {
                $kids = @(Get-ChildItem -LiteralPath $full -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $cacheRx -and -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
            } catch { }
            foreach ($k in $kids) {
                $rid = 'gen-' + (($k.FullName.ToLowerInvariant()) -replace '[^a-z0-9]+', '-')
                if ($rid.Length -gt 70) { $rid = $rid.Substring($rid.Length - 70) }
                $clean.Add([pscustomobject]@{
                        id = $rid; category = 'apps'; type = 'clear'; path = $k.FullName
                        filter = ''; recurse = $false; keep = 1
                        allowJunction = $false; allowOtherDrives = $false
                        desc = ($d.Name + ' / ' + $k.Name); detail = $k.FullName
                        risk = 'safe'; enabled = $true; defaultCheck = $true
                    })
            }
        }
    }
    return @{ Dirs = @($dirs); CleanRules = @($clean); MigrateDirs = @($migrate) }
}

# ---------------------------------------------------------------- other drives

function Get-CleanFixedDrives {
    $out = New-Object System.Collections.Generic.List[object]
    try {
        foreach ($d in @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' -ErrorAction SilentlyContinue)) {
            $out.Add([pscustomobject]@{
                    Drive = [string]$d.DeviceID; Label = [string]$d.VolumeName
                    TotalGB = [math]::Round([double]$d.Size / 1GB, 0)
                    FreeGB = [math]::Round([double]$d.FreeSpace / 1GB, 1)
                })
        }
    } catch { }
    return $out
}

# Instantiate the category "otherdrive" templates for one drive (@DRIVE@ placeholder).
function Expand-CleanDriveRules {
    param([object[]]$Rules, [string]$Drive)
    $out = New-Object System.Collections.Generic.List[object]
    $drv = ([string]$Drive).TrimEnd('\')
    if (-not $drv) { return $out }
    $letter = $drv.Substring(0, 1).ToLowerInvariant()
    foreach ($r in @($Rules)) {
        if ([string]$r.category -ne 'otherdrive') { continue }
        if ($r.enabled -eq $false) { continue }
        $nr = [pscustomobject]@{
            id = ([string]$r.id + '-' + $letter); category = 'otherdrive'; type = [string]$r.type
            path = (([string]$r.path).Replace('@DRIVE@', $drv))
            filter = [string]$r.filter; recurse = ($r.recurse -eq $true); keep = 1
            allowJunction = ($r.allowJunction -eq $true); allowOtherDrives = $true
            desc = [string]$r.desc; detail = [string]$r.detail; risk = [string]$r.risk
            enabled = $true; defaultCheck = ($r.defaultCheck -eq $true)
        }
        if ($r.PSObject.Properties['keep'] -and $r.keep) { $nr.keep = [int]$r.keep }
        if ($r.PSObject.Properties['paths']) {
            $arr = @()
            foreach ($p in @($r.paths)) { $arr += ([string]$p).Replace('@DRIVE@', $drv) }
            $nr | Add-Member -NotePropertyName paths -NotePropertyValue $arr -Force
        }
        $out.Add($nr)
    }
    return $out
}

function Get-CleanDriveFolders {
    param([string]$Drive)
    $out = New-Object System.Collections.Generic.List[string]
    $root = ([string]$Drive).TrimEnd('\') + '\'
    if (-not (Test-Path -LiteralPath $root)) { return $out }
    try {
        foreach ($d in @(Get-ChildItem -LiteralPath $root -Directory -Force -ErrorAction SilentlyContinue)) {
            if ($d.Name -match '^(?i)\$recycle\.bin$|^system volume information$') { continue }
            if ($d.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            $out.Add($d.FullName)
        }
    } catch { }
    return $out
}
