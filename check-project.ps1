# check-project.ps1 -- READ ONLY project self check for the C: cleanup tool.
#   1. every .ps1 parses (no syntax errors)
#   2. dist\ is in sync with the sources it was built from
#   3. no script has an ACTIVE line that deletes the Riot install ledger
#   4. exe exists and is newer than the sources
$ErrorActionPreference = 'SilentlyContinue'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition
# works both when this file sits inside the project folder and one level above it
if (Test-Path -LiteralPath (Join-Path $root 'CleanCEngine.ps1')) {
    $portable = $root
} elseif (Test-Path -LiteralPath (Join-Path $root 'portable\CleanCEngine.ps1')) {
    $portable = Join-Path $root 'portable'
} else {
    $portable = $root
}
$dist = Join-Path $portable 'dist'
$fail = 0

Write-Host ''
Write-Host '===== 1. syntax check =====' -ForegroundColor Cyan
foreach ($f in @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.ps1' -ErrorAction SilentlyContinue)) {
    if ($f.FullName -match '\\backups\\') { continue }
    $errs = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$errs)
    if ($errs -and $errs.Count -gt 0) {
        Write-Host ('  SYNTAX ERROR  ' + $f.FullName) -ForegroundColor Red
        foreach ($e in $errs) { Write-Host ('      line ' + $e.Extent.StartLineNumber + ': ' + $e.Message) -ForegroundColor Red }
        $fail++
    } else {
        Write-Host ('  ok  ' + $f.FullName.Substring($root.Length + 1))
    }
}

Write-Host ''
Write-Host '===== 2. dist in sync with sources =====' -ForegroundColor Cyan
$shared = @('CleanCEngine.ps1', 'rules.default.json', 'rules.local.json', 'ui-text.json', 'discover.ps1', 'test-engine.ps1', 'README.md')
foreach ($n in $shared) {
    $a = Join-Path $portable $n
    $b = Join-Path $dist $n
    if (-not (Test-Path -LiteralPath $a)) { continue }
    if (-not (Test-Path -LiteralPath $b)) { Write-Host ('  MISSING in dist: ' + $n) -ForegroundColor Red; $fail++; continue }
    $ha = (Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash
    $hb = (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash
    if ($ha -eq $hb) { Write-Host ('  same  ' + $n) }
    else { Write-Host ('  DIFFERS  ' + $n + '  -> re-run build-exe.ps1') -ForegroundColor Yellow; $fail++ }
}

Write-Host ''
Write-Host '===== 3. Riot ledger must never be an active delete target =====' -ForegroundColor Cyan
$bad = 0
foreach ($f in @(Get-ChildItem -LiteralPath $root -Recurse -File -Include '*.ps1', '*.cmd', '*.json' -ErrorAction SilentlyContinue)) {
    if ($f.FullName -match '\\backups\\') { continue }
    $isJson = ($f.Extension -eq '.json')
    $i = 0
    foreach ($line in @(Get-Content -LiteralPath $f.FullName -ErrorAction SilentlyContinue)) {
        $i++
        if ($line -notmatch 'Riot Games\\Metadata|RiotClientInstalls') { continue }
        $t = $line.Trim()
        $isComment = $t.StartsWith('#') -or $t.StartsWith('rem ') -or $t.StartsWith('//') -or $t.StartsWith('_comment')
        if ($isComment) { continue }
        $flag = $false
        if ($isJson) {
            # a JSON rule may only mention the ledger when it is explicitly disabled
            if ($line -notmatch '"enabled"\s*:\s*false') { $flag = $true }
        } else {
            # a script may only mention the ledger in comments or in the protected list.
            # Anything that looks like a delete ACTION is a regression.
            $isAction = $line -match '(Clear-Dir|Remove-Item|Del-Dir|Remove-Glob|Del-Files|rd /s|rmdir|del )'
            $isProtectedEntry = $line -match "'c:\\programdata\\riot"
            if ($isAction -and -not $isProtectedEntry) { $flag = $true }
        }
        if ($flag) {
            Write-Host ('  ACTIVE DELETE TARGET: {0} line {1}' -f $f.FullName.Substring($root.Length + 1), $i) -ForegroundColor Red
            Write-Host ('      ' + $t) -ForegroundColor Red
            $bad++
            $fail++
        }
    }
}
if ($bad -eq 0) { Write-Host '  no active deletes found (rules disabled / protected / comments only)' -ForegroundColor Green }

Write-Host ''
Write-Host '===== 4. exe build =====' -ForegroundColor Cyan
$exe = Join-Path $dist 'CleanC.exe'
if (Test-Path -LiteralPath $exe) {
    $e = Get-Item -LiteralPath $exe
    $engine = Get-Item -LiteralPath (Join-Path $portable 'CleanCEngine.ps1')
    $app = Get-Item -LiteralPath (Join-Path $portable 'app.ps1')
    Write-Host ('  exe      : {0:N0} KB   built {1}' -f ($e.Length / 1KB), $e.LastWriteTime)
    Write-Host ('  app.ps1  : modified {0}' -f $app.LastWriteTime)
    if ($e.LastWriteTime -lt $app.LastWriteTime) {
        Write-Host '  exe is OLDER than app.ps1 -> re-run build-exe.ps1' -ForegroundColor Yellow
        $fail++
    } else {
        Write-Host '  exe is current' -ForegroundColor Green
    }
} else {
    Write-Host '  dist\CleanC.exe missing -> run build-exe.ps1' -ForegroundColor Red
    $fail++
}

Write-Host ''
$c = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
Write-Host ('C: free {0:N2} GB' -f ($c.FreeSpace / 1GB))
Write-Host ('Riot ledger now: {0}' -f $(if (Test-Path 'C:\ProgramData\Riot Games\Metadata\*') { 'HAS CONTENT (good)' } else { 'EMPTY - run the launcher repair once to rebuild it' }))
Write-Host ''
if ($fail -eq 0) { Write-Host 'ALL CHECKS PASSED' -ForegroundColor Green; exit 0 }
else { Write-Host ('{0} problem(s) found' -f $fail) -ForegroundColor Red; exit 1 }
