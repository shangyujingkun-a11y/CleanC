# check-project.ps1 -- READ ONLY self check. Works in two modes:
#   SOURCE mode  (run in the project folder): syntax + ASCII, dist-vs-source hashes, ledger guard, exe freshness
#   RUNTIME mode (run inside a copied dist\ folder): exe present, data files load, ledger guard
$ErrorActionPreference = 'SilentlyContinue'
$root = Split-Path -Parent $MyInvocation.MyCommand.Definition

$portable = $root
if ((-not (Test-Path -LiteralPath (Join-Path $root 'CleanCEngine.ps1'))) -and (Test-Path -LiteralPath (Join-Path $root 'portable\CleanCEngine.ps1'))) {
    $portable = Join-Path $root 'portable'
}
$dist = Join-Path $portable 'dist'
$runtimeOnly = $false
if (-not (Test-Path -LiteralPath (Join-Path $dist 'CleanCEngine.ps1'))) {
    # no dist subfolder -> we are inside the runtime folder itself (copied dist)
    $runtimeOnly = $true
    $dist = $portable
}
$fail = 0

Write-Host ''
Write-Host ('===== CleanC self check  |  mode: ' + $(if ($runtimeOnly) { 'RUNTIME (copied dist)' } else { 'SOURCE' }) + ' =====') -ForegroundColor Cyan

if (-not $runtimeOnly) {
    Write-Host ''
    Write-Host '===== 1. syntax + ASCII check (.ps1 must not contain non-ASCII text) =====' -ForegroundColor Cyan
    foreach ($f in @(Get-ChildItem -LiteralPath $portable -Recurse -File -Filter '*.ps1' -ErrorAction SilentlyContinue)) {
        if ($f.FullName -match '\\backups\\' -or $f.FullName -match '\\dist\\') { continue }
        $errs = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$errs)
        $badChars = 0
        try {
            $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
            foreach ($b in $bytes) { if ($b -gt 127) { $badChars++ } }
        } catch { }
        if ($errs -and $errs.Count -gt 0) {
            Write-Host ('  SYNTAX ERROR  ' + $f.Name) -ForegroundColor Red
            foreach ($e in $errs) { Write-Host ('      line ' + $e.Extent.StartLineNumber + ': ' + $e.Message) -ForegroundColor Red }
            $fail++
        } elseif ($badChars -gt 0) {
            Write-Host ('  NON-ASCII BYTES  ' + $f.Name + '  (' + $badChars + ' bytes) - move the text to a JSON file') -ForegroundColor Red
            $fail++
        } else {
            Write-Host ('  ok  ' + $f.Name)
        }
    }

    foreach ($f in @(Get-ChildItem -LiteralPath (Join-Path $portable 'src') -File -Filter '*.cs' -ErrorAction SilentlyContinue)) {
        $badChars = 0
        try {
            $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
            foreach ($b in $bytes) { if ($b -gt 127) { $badChars++ } }
        } catch { }
        if ($badChars -gt 0) {
            Write-Host ('  NON-ASCII BYTES  src\' + $f.Name + '  (' + $badChars + ' bytes) - move the text to a JSON file') -ForegroundColor Red
            $fail++
        } else {
            Write-Host ('  ok  src\' + $f.Name)
        }
    }

    Write-Host ''
    Write-Host '===== 2. dist in sync with sources =====' -ForegroundColor Cyan
    $shared = @('CleanCEngine.ps1', 'CleanC.ps1', 'rules.default.json', 'rules.local.json', 'profiles.json', 'shaders.json', 'ui-text.json', 'discover.ps1', 'test-engine.ps1', 'check-project.ps1', 'README.md', 'CleanC.ico', 'logo64.png')
    foreach ($n in $shared) {
        $a = Join-Path $portable $n
        $b = Join-Path $dist $n
        if (-not (Test-Path -LiteralPath $a)) { Write-Host ('  MISSING in source: ' + $n) -ForegroundColor Red; $fail++; continue }
        if (-not (Test-Path -LiteralPath $b)) { Write-Host ('  MISSING in dist: ' + $n) -ForegroundColor Red; $fail++; continue }
        $ha = (Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash
        $hb = (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash
        if ($ha -eq $hb) { Write-Host ('  same  ' + $n) }
        else { Write-Host ('  DIFFERS  ' + $n + '  -> run update.ps1') -ForegroundColor Yellow; $fail++ }
    }
    $shotSrc = Join-Path $portable 'screenshots'
    $shotDst = Join-Path $dist 'screenshots'
    if (Test-Path -LiteralPath $shotSrc) {
        foreach ($f in @(Get-ChildItem -LiteralPath $shotSrc -File)) {
            $b = Join-Path $shotDst $f.Name
            if (-not (Test-Path -LiteralPath $b)) { Write-Host ('  MISSING in dist: screenshots\' + $f.Name) -ForegroundColor Red; $fail++; continue }
            $ha = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
            $hb = (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash
            if ($ha -eq $hb) { Write-Host ('  same  screenshots\' + $f.Name) }
            else { Write-Host ('  DIFFERS  screenshots\' + $f.Name + '  -> run update.ps1') -ForegroundColor Yellow; $fail++ }
        }
    }
}

Write-Host ''
Write-Host '===== 3. Riot ledger must never be an active delete target =====' -ForegroundColor Cyan
$bad = 0
foreach ($f in @(Get-ChildItem -LiteralPath $portable -Recurse -File -Include '*.ps1', '*.cmd', '*.json', '*.cs' -ErrorAction SilentlyContinue)) {
    if ($f.FullName -match '\\backups\\') { continue }
    if (-not $runtimeOnly -and $f.FullName -match '\\dist\\') { continue }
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
            if ($line -notmatch '"enabled"\s*:\s*false') { $flag = $true }
        } else {
            $isAction = $line -match '(Clear-Dir|Remove-Item|Del-Dir|Remove-Glob|Del-Files|rd /s|rmdir|del )'
            $isProtectedEntry = $line -match "'c:\\programdata\\riot"
            if ($isAction -and -not $isProtectedEntry) { $flag = $true }
        }
        if ($flag) {
            Write-Host ('  ACTIVE DELETE TARGET: {0} line {1}' -f $f.Name, $i) -ForegroundColor Red
            Write-Host ('      ' + $t) -ForegroundColor Red
            $bad++
            $fail++
        }
    }
}
if ($bad -eq 0) { Write-Host '  no active deletes found (rules disabled / protected / comments only)' -ForegroundColor Green }

Write-Host ''
Write-Host '===== 4. runtime files =====' -ForegroundColor Cyan
$exe = Join-Path $dist 'CleanC.exe'
if (Test-Path -LiteralPath $exe) {
    $e = Get-Item -LiteralPath $exe
    Write-Host ('  exe      : {0:N0} KB   built {1}' -f ($e.Length / 1KB), $e.LastWriteTime)
    if (-not $runtimeOnly) {
        $newest = Get-Item -LiteralPath (Join-Path $portable 'version.txt')
        foreach ($cs in @(Get-ChildItem -LiteralPath (Join-Path $portable 'src') -File -Filter '*.cs' -ErrorAction SilentlyContinue)) {
            if ($cs.LastWriteTime -gt $newest.LastWriteTime) { $newest = $cs }
        }
        Write-Host ('  sources  : newest is {0}  ({1})' -f $newest.Name, $newest.LastWriteTime)
        if ($e.LastWriteTime -lt $newest.LastWriteTime) { Write-Host '  exe is OLDER than src\*.cs / version.txt -> run update.ps1' -ForegroundColor Yellow; $fail++ }
        else { Write-Host '  exe is current' -ForegroundColor Green }
    }
} else {
    Write-Host '  CleanC.exe missing -> run build-exe.ps1' -ForegroundColor Red
    $fail++
}

Write-Host ''
Write-Host '===== 5. engine + data load =====' -ForegroundColor Cyan
. (Join-Path $dist 'CleanCEngine.ps1')
$catalog = Get-CleanCatalog -DefaultFile (Join-Path $dist 'rules.default.json') -LocalFile (Join-Path $dist 'rules.local.json')
$rules = @($catalog.Rules)
if ($rules.Count -gt 0) {
    Write-Host ('  rules loaded: {0}  in {1} categories' -f $rules.Count, @($catalog.Categories).Count) -ForegroundColor Green
    $legacy = @($rules | Where-Object { $_.PSObject.Properties['tier'] })
    if ($legacy.Count -gt 0) { Write-Host ('  FAIL: {0} rule(s) still carry the removed tier field' -f $legacy.Count) -ForegroundColor Red; $fail++ }
    $nocat = @($rules | Where-Object { -not $_.category })
    if ($nocat.Count -gt 0) { Write-Host ('  FAIL: {0} rule(s) without category' -f $nocat.Count) -ForegroundColor Red; $fail++ }
} else { Write-Host '  NO rules loaded (check rules.default.json)' -ForegroundColor Red; $fail++ }
$profs = @(Get-CleanProfiles -File (Join-Path $dist 'profiles.json'))
if ($profs.Count -gt 0) { Write-Host ('  profiles loaded: ' + $profs.Count) -ForegroundColor Green }
else { Write-Host '  FAIL: no app profiles loaded (profiles.json)' -ForegroundColor Red; $fail++ }
$sh = @(Get-CleanShaderItems -File (Join-Path $dist 'shaders.json'))
if ($sh.Count -gt 0) {
    $mg = @($sh | Where-Object { $_.migratable -eq $true }).Count
    Write-Host ('  shader items loaded: {0}  (migratable {1})' -f $sh.Count, $mg) -ForegroundColor Green
} else { Write-Host '  FAIL: no shader items loaded (shaders.json)' -ForegroundColor Red; $fail++ }

$guard = 0
foreach ($path in @('C:\ProgramData\Riot Games\Metadata', 'C:\ProgramData\Riot Games\RiotClientInstalls.json')) {
    $r = Test-CleanTargetSafe -Path $path -FileOp $false
    if ($r) { Write-Host ('  protected OK  ' + $path + '  -> ' + $r) -ForegroundColor Green }
    else { Write-Host ('  FAIL: NOT protected  ' + $path) -ForegroundColor Red; $fail++; $guard++ }
}

Write-Host ''
$c = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
Write-Host ('C: free {0:N2} GB' -f ($c.FreeSpace / 1GB))
Write-Host ('Riot ledger now: {0}' -f $(if (Test-Path 'C:\ProgramData\Riot Games\Metadata\*') { 'HAS CONTENT (good)' } else { 'EMPTY - run the launcher repair once to rebuild it' }))
Write-Host ''
if ($fail -eq 0) { Write-Host 'ALL CHECKS PASSED' -ForegroundColor Green; exit 0 }
else { Write-Host ('{0} problem(s) found' -f $fail) -ForegroundColor Red; exit 1 }
