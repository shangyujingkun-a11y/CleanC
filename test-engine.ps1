# test-engine.ps1 -- read only smoke test for CleanCEngine.ps1 (no deletions)
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
. (Join-Path $here 'CleanCEngine.ps1')

$fail = 0
$catalog = Get-CleanCatalog -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
$rules = @($catalog.Rules)
$cats = @($catalog.Categories)
Write-Host ('rules loaded: {0}   categories: {1}' -f $rules.Count, $cats.Count)
if ($rules.Count -lt 1) { $fail++ }
foreach ($r in $rules) {
    if (-not $r.id -or -not $r.category) { Write-Host ('  BAD RULE: ' + [string]$r.id) -ForegroundColor Red; $fail++ }
    if ($r.PSObject.Properties['tier']) { Write-Host ('  LEGACY tier field on ' + $r.id) -ForegroundColor Red; $fail++ }
}

Write-Host ''
Write-Host 'shader cache items:'
$sh = @(Get-CleanShaderItems -File (Join-Path $here 'shaders.json'))
$mg = @($sh | Where-Object { $_.migratable -eq $true }).Count
Write-Host ('  total={0} migratable={1}' -f $sh.Count, $mg)
if ($sh.Count -lt 1) { $fail++ }
if ($sh.Count -gt 0) {
    $one = @($sh | Where-Object { $_.migratable -eq $true } | Select-Object -First 1)
    if ($one.Count -gt 0) {
        $sr = Get-CleanShaderRule -Item $one[0]
        Write-Host ('  rule: {0} type={1} path={2}' -f $sr.id, $sr.type, $sr.path)
    }
}

Write-Host ''
Write-Host 'software profiles:'
$profs = @(Get-CleanProfiles -File (Join-Path $here 'profiles.json'))
Write-Host ('  profiles: ' + $profs.Count)
if ($profs.Count -lt 1) { $fail++ }
foreach ($pid2 in @('chrome', 'steam')) {
    $pr = @($profs | Where-Object { $_.id -eq $pid2 } | Select-Object -First 1)
    if ($pr.Count -eq 0) { Write-Host ('  missing profile: ' + $pid2) -ForegroundColor Yellow; continue }
    $cr = @(Get-CleanProfileCleanRules -Profile $pr[0])
    $ml = @(Get-CleanProfileMigrateList -Profile $pr[0])
    Write-Host ('  {0,-8} cleanRules={1} migrateDirs={2}' -f $pid2, $cr.Count, $ml.Count)
}

Write-Host ''
Write-Host 'installed software scan (read only):'
$soft = @(Get-CleanSoftwareList -Profiles $profs)
$matched = @($soft | Where-Object { $_.Profile }).Count
Write-Host ('  apps={0} matchedProfiles={1}' -f $soft.Count, $matched)
if ($soft.Count -lt 1) { $fail++ }

Write-Host ''
Write-Host 'fixed drives + other-drive rules:'
$drv = @(Get-CleanFixedDrives)
Write-Host ('  drives: ' + (@($drv | ForEach-Object { [string]$_.Drive }) -join ', '))
if ($drv.Count -lt 1) { $fail++ }
$od = @($rules | Where-Object { $_.category -eq 'otherdrive' })
Write-Host ('  otherdrive template rules: ' + $od.Count)

Write-Host ''
Write-Host 'dry-run measure on sample rules:'
foreach ($id in @('os-temp-user', 'browser-edge-cache', 'dev-npm-cache', 'launcher-steam-htmlcache', 'od-recyclebin')) {
    $r = @($rules | Where-Object { $_.id -eq $id } | Select-Object -First 1)
    if ($r.Count -eq 0) { Write-Host ('  missing rule: ' + $id) -ForegroundColor Yellow; continue }
    $m = Measure-CleanRule -Rule $r[0]
    Write-Host ('  {0,-26} type={1,-12} measured={2} MB known={3}' -f $r[0].id, $r[0].type, $m.MB, $m.Known)
}

Write-Host ''
Write-Host 'safety check samples:'
foreach ($p in @('C:\', 'C:\Windows', 'C:\Users', 'C:\Windows\System32', "$env:USERPROFILE", "$env:USERPROFILE\Documents", "$env:LOCALAPPDATA\Temp", "$env:LOCALAPPDATA\NVIDIA\DXCache")) {
    $reason = Test-CleanTargetSafe -Path $p -FileOp $false
    if (-not $reason) { $reason = 'ALLOWED' }
    Write-Host ('  {0,-45} {1}' -f $p, $reason)
}
Write-Host ''
Write-Host 'regression checks (must all be protected):'
foreach ($p in @('C:\ProgramData\Riot Games\Metadata', 'C:\ProgramData\Riot Games\RiotClientInstalls.json', 'C:\Windows\Installer', 'C:\Windows\WinSxS', 'C:\Windows\System32\drivers', 'C:\Program Files\WindowsApps')) {
    if (-not (Test-Path -LiteralPath $p)) { continue }
    $r = Test-CleanTargetSafe -Path $p -FileOp $false
    if ($r) { Write-Host ('  OK    {0,-52} -> {1}' -f $p, $r) -ForegroundColor Green }
    else { Write-Host ('  FAIL  {0,-52} -> NOT PROTECTED' -f $p) -ForegroundColor Red; $fail++ }
}

Write-Host ''
Write-Host 'shallow top-level rules (existing ones must not be too shallow):'
foreach ($p in @('C:\Temp', 'C:\NVIDIA', 'C:\AMD', 'C:\Intel', 'C:\DiskGenius_WinPE')) {
    if (-not (Test-Path -LiteralPath $p)) { continue }
    $r = Test-CleanTargetSafe -Path $p -FileOp $false
    if ($r -eq 'too shallow') { Write-Host ('  FAIL  {0,-30} -> too shallow' -f $p) -ForegroundColor Red; $fail++ }
    else {
        if (-not $r) { $r = 'ALLOWED' }
        Write-Host ('  OK    {0,-30} -> {1}' -f $p, $r) -ForegroundColor Green
    }
}

$md = @($rules | Where-Object { $_.id -eq 'os-memorydmp' } | Select-Object -First 1)
if ($md.Count -eq 0 -or $md[0].type -ne 'delete' -or -not ([string]$md[0].path).EndsWith('MEMORY.DMP')) {
    Write-Host '  FAIL  os-memorydmp rule is not a direct file delete' -ForegroundColor Red; $fail++
} else {
    Write-Host ('  OK    os-memorydmp -> ' + $md[0].type + ' ' + $md[0].path) -ForegroundColor Green
}
$wx = @($rules | Where-Object { $_.id -eq 'sys-winsxs-temp' })
if ($wx.Count -gt 0) { Write-Host '  FAIL  sys-winsxs-temp rule is still present' -ForegroundColor Red; $fail++ }
else { Write-Host '  OK    sys-winsxs-temp rule removed' -ForegroundColor Green }
if ($fail -gt 0) { Write-Host ('FAILED: ' + $fail + ' check(s)') -ForegroundColor Red; exit 4 }

Write-Host ''
Write-Host 'TEST DONE'
