# test-engine.ps1 -- read only smoke test for CleanCEngine.ps1 (no deletions)
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
. (Join-Path $here 'CleanCEngine.ps1')

$rules = Get-CleanRules -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
Write-Host ('rules loaded: ' + $rules.Count)

$pick = @('gpu-nvidia-dxcache', 'updater-scan-placeholder', 'os-recyclebin', 'os-thumbnails', 't2-shader-precache', 'app-5e-cache')
foreach ($id in $pick) {
    $r = $rules | Where-Object { $_.id -eq $id } | Select-Object -First 1
    if (-not $r) { Write-Host ('  missing rule: ' + $id); continue }
    $m = Measure-CleanRule -Rule $r
    Write-Host ('  {0,-24} type={1,-12} measured={2} MB known={3}' -f $r.id, $r.type, $m.MB, $m.Known)
}

Write-Host ''
Write-Host 'dry-run invoke on three rules:'
foreach ($id in @('gpu-nvidia-glcache', 'os-thumbnails', 'app-5e-cache')) {
    $r = $rules | Where-Object { $_.id -eq $id } | Select-Object -First 1
    if (-not $r) { continue }
    $res = Invoke-CleanRule -Rule $r -Apply $false
    Write-Host ('  {0,-24} wouldFree={1} MB locked={2} skipped={3} note={4}' -f $id, $res.FreedMB, $res.Locked, $res.Skipped, $res.Note)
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
$fail = 0
foreach ($p in @('C:\ProgramData\Riot Games\Metadata', 'C:\ProgramData\Riot Games\RiotClientInstalls.json')) {
    $r = Test-CleanTargetSafe -Path $p -FileOp $false
    if ($r) { Write-Host ('  OK    {0,-52} -> {1}' -f $p, $r) -ForegroundColor Green }
    else { Write-Host ('  FAIL  {0,-52} -> NOT PROTECTED' -f $p) -ForegroundColor Red; $fail++ }
}
if ($fail -gt 0) { Write-Host ('REGRESSION: ' + $fail + ' critical path(s) unprotected') -ForegroundColor Red; exit 4 }

Write-Host ''
Write-Host 'TEST DONE'
