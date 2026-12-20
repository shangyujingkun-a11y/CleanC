# verify-exe.ps1 -- prove dist\CleanC.exe actually runs, without opening a window.
# It drops a marker file (selftest.flag) next to the exe; CleanC.exe sees it at startup,
# runs its self test, writes selftest-result.txt and exits.
$ErrorActionPreference = 'SilentlyContinue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
$outDir = Join-Path $here 'dist'
$exe = Join-Path $outDir 'CleanC.exe'
if (-not (Test-Path -LiteralPath $exe)) { Write-Host 'exe not found - run build-exe.ps1 first'; exit 1 }

$flag = Join-Path $outDir 'selftest.flag'
$result = Join-Path $outDir 'selftest-result.txt'
if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result -Force }
'go' | Set-Content -LiteralPath $flag -Encoding ASCII

Write-Host ('launching: ' + $exe)
$p = Start-Process -FilePath $exe -PassThru
$ok = $p.WaitForExit(60000)
if (Test-Path -LiteralPath $flag) { Remove-Item -LiteralPath $flag -Force -ErrorAction SilentlyContinue }
if (-not $ok) {
    Write-Host 'did NOT exit within 60s - killing it (marker file ignored, GUI opened)' -ForegroundColor Yellow
    $p.Kill()
    Start-Sleep -Seconds 1
    if (Test-Path -LiteralPath $flag) { Remove-Item -LiteralPath $flag -Force }
    Write-Host 'RESULT: FAIL - exe did not honour selftest.flag'
    exit 2
}
Write-Host ('exit code: ' + $p.ExitCode)
if (Test-Path -LiteralPath $result) {
    Write-Host ('result file: ' + (Get-Content -LiteralPath $result -Raw).Trim()) -ForegroundColor Green
    Write-Host 'RESULT: OK - exe runs, self test passed' -ForegroundColor Green
} else {
    Write-Host 'RESULT: exe exited but wrote no result file' -ForegroundColor Red
    exit 3
}
