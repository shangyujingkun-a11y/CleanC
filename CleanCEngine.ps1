# CleanCEngine.ps1 -- shared library. DOT-SOURCE this file, do not run it directly.
# Provides all cleanup primitives; the CLI (CleanC.ps1) and the GUI (app.ps1) are thin front-ends.
# ASCII only: Windows PowerShell 5.1 reads BOM-less .ps1 as ANSI, so non-ASCII literals here
# would turn into mojibake. All display text lives in JSON (UTF-8) instead.

$script:CleanAllowedDrive = 'C:'

$script:CleanProtected = @(
    'c:\windows', 'c:\program files', 'c:\program files (x86)', 'c:\programdata', 'c:\users',
    'c:\windows\system32', 'c:\windows\syswow64', 'c:\windows\winsxs', 'c:\windows\installer',
    'c:\windows\fonts', 'c:\windows\servicing', 'c:\windows\assembly', 'c:\windows\systemapps',
    'c:\recovery', 'c:\$recycle.bin',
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
    "$env:USERPROFILE\AppData\LocalLow"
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
    $d = Get-CimInstance Win32_LogicalDisk -Filter ("DeviceID='{0}'" -f $Drive)
    if (-not $d) { return 0 }
    return [double]$d.FreeSpace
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
    if (-not $FileOp) {
        if ($script:CleanProtectedUser -contains $low) { return 'protected user path' }
    }
    $parts = @($full.Split('\') | Where-Object { $_ -ne '' })
    if ($parts.Count -lt 3) { return 'too shallow' }
    foreach ($p in $script:CleanProtected) { if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' } }
    foreach ($p in $script:CleanProtectedUser) { if ($p.StartsWith($low + '\')) { return 'ancestor of protected path' } }
    if (-not $AllowJunction) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            return ('junction -> ' + ($item.Target | Select-Object -First 1))
        }
    }
    return $null
}

function Get-CleanRules {
    param([string]$DefaultFile, [string]$LocalFile)
    $rules = New-Object System.Collections.Generic.List[object]
    $index = @{}
    foreach ($f in @($DefaultFile, $LocalFile)) {
        if (-not $f) { continue }
        if (-not (Test-Path -LiteralPath $f)) { continue }
        $raw = Get-Content -LiteralPath $f -Raw -Encoding UTF8
        if (-not $raw) { continue }
        $obj = $null
        try { $obj = $raw | ConvertFrom-Json } catch { continue }
        $list = @()
        if ($obj -and $obj.rules) { $list = @($obj.rules) } elseif ($obj) { $list = @($obj) }
        $isLocal = ($f -eq $LocalFile)
        foreach ($r in $list) {
            if (-not $r.id) { continue }
            if ($isLocal -and $index.ContainsKey($r.id)) { $rules[$index[$r.id]] = $r }
            elseif ($index.ContainsKey($r.id)) { continue }
            else { $index[$r.id] = $rules.Count; $rules.Add($r) }
        }
    }
    return $rules
}

# Expand a rule into the concrete directories it targets (wildcards allowed). Returns @() when nothing matches.
function Resolve-CleanTargets {
    param([object]$Rule)
    $path = [Environment]::ExpandEnvironmentVariables([string]$Rule.path)
    if (-not $path) { return @() }
    if ($path -match '[\*\?]') {
        $dirs = @(Get-ChildItem -Path $path -Directory -Force -ErrorAction SilentlyContinue)
        return @($dirs | ForEach-Object { $_.FullName })
    }
    return @($path)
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

function Measure-CleanRule {
    param([object]$Rule)
    $tot = 0
    if ($Rule.type -eq 'dism') { return @{ MB = 0; Known = $false } }
    if ($Rule.type -eq 'recyclebin') {
        $b = Get-CleanBytes 'C:\$Recycle.Bin'
        if ($b -lt 0) { $b = 0 }
        return @{ MB = [math]::Round($b / 1MB, 1); Known = $true }
    }
    if ($Rule.type -eq 'updater-scan') {
        $pat = '-updater$'
        if ($Rule.pattern) { $pat = [string]$Rule.pattern }
        foreach ($d in (Get-CleanRuleTargets -Rule $Rule)) {
            foreach ($u in @(Get-ChildItem -LiteralPath $d -Directory -Force | Where-Object { $_.Name -match $pat })) {
                $b = Get-CleanBytes $u.FullName
                if ($b -gt 0) { $tot += $b }
            }
        }
        return @{ MB = [math]::Round($tot / 1MB, 1); Known = $true }
    }
    foreach ($t in (Get-CleanRuleTargets -Rule $Rule)) {
        if ($Rule.type -eq 'files') {
            $flt = [string]$Rule.filter
            if (-not $flt -or $flt -eq '*' -or $flt -eq '*.*') { continue }
            $rec = ($Rule.recurse -eq $true)
            $fs = @(Get-CleanFilesFast -Root $t -Filter $flt -Recurse $rec)
            if ($fs.Count -gt 0) { $tot += ($fs | Measure-Object Length -Sum).Sum }
        } elseif ($Rule.type -eq 'keepnewest') {
            $keep = 1
            if ($Rule.keep) { $keep = [int]$Rule.keep }
            $kids = @(Get-ChildItem -LiteralPath $t -Force | Sort-Object LastWriteTime -Descending | Select-Object -Skip $keep)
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
        $kids = @(Get-ChildItem -LiteralPath $Dir -Force | Sort-Object LastWriteTime -Descending)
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
    foreach ($i in @(Get-ChildItem -LiteralPath $Dir -Force)) {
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

    if ($Rule.type -eq 'dism') {
        if ($OnProgress) { & $OnProgress $label 0 }
        if ($Apply) {
            $null = & cmd /c 'dism /Online /Cleanup-Image /StartComponentCleanup' 2>&1
        }
        return $out
    }
    if ($Rule.type -eq 'recyclebin') {
        $b = Get-CleanBytes 'C:\$Recycle.Bin'
        if ($b -lt 0) { $b = 0 }
        if ($OnProgress) { & $OnProgress $label ([math]::Round($b / 1MB, 1)) }
        if ($Apply -and $b -gt 0) {
            Clear-RecycleBin -Force -ErrorAction SilentlyContinue
            $out.FreedMB = [math]::Round($b / 1MB, 1)
        }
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
            foreach ($u in @(Get-ChildItem -LiteralPath $t -Directory -Force | Where-Object { $_.Name -match $pat })) {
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
