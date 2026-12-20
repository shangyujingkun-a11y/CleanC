# update.ps1 -- ONE command to publish local changes into dist\ and verify everything.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File update.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File update.ps1 -Zip
#   powershell -NoProfile -ExecutionPolicy Bypass -File update.ps1 -Zip -Push -Message "fix: ..."
#
# Steps:
#   1. build-exe.ps1   compile src\*.cs -> dist\CleanC.exe and copy rules/engine/scripts into dist\
#   2. check-project.ps1  syntax, dist-vs-source hashes, Riot-ledger guard, exe freshness
#   3. (-Zip)  make-zip.ps1   refresh ..\CleanC-<version>-dist.zip for a GitHub release
#   4. (-Push) commit + push to GitHub
[CmdletBinding()]
param(
    [switch]$Zip,
    [switch]$Push,
    [string]$Version = '',
    [string]$Message = ''
)

$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition

Write-Host ''
Write-Host '########## STEP 1/4   build dist ##########' -ForegroundColor Cyan
& (Join-Path $here 'build-exe.ps1')

Write-Host ''
Write-Host '########## STEP 2/4   project check ##########' -ForegroundColor Cyan
& (Join-Path $here 'check-project.ps1')
$check = $LASTEXITCODE

if ($Zip) {
    Write-Host ''
    Write-Host '########## STEP 3/4   release zip ##########' -ForegroundColor Cyan
    $zipArgs = @{}
    if ($Version) { $zipArgs['Version'] = $Version }
    & (Join-Path $here 'make-zip.ps1') @zipArgs
} else {
    Write-Host ''
    Write-Host '########## STEP 3/4   skipped (no -Zip) ##########' -ForegroundColor DarkGray
}

if ($Push) {
    Write-Host ''
    Write-Host '########## STEP 4/4   git commit + push ##########' -ForegroundColor Cyan
    $msg = $Message
    if (-not $msg) { $msg = 'update: rebuild dist from sources' }
    Push-Location $here
    git add -A
    git -c user.name='syjk2' -c user.email='shangyujingkun@gmail.com' commit -m $msg
    git push origin main
    Write-Host '--- recent commits ---'
    git log --oneline | Select-Object -First 3
    Write-Host '--- remote ---'
    git ls-remote origin | Select-Object -First 2
    Pop-Location
} else {
    Write-Host ''
    Write-Host '########## STEP 4/4   skipped (no -Push) ##########' -ForegroundColor DarkGray
}

Write-Host ''
if ($check -eq 0) {
    Write-Host 'UPDATE COMPLETE - dist is in sync with the sources and all checks passed' -ForegroundColor Green
} else {
    Write-Host ('UPDATE FINISHED WITH ' + $check + ' CHECK PROBLEM(S) - see above') -ForegroundColor Red
}
exit $check
