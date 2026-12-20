# make-zip.ps1 -- build a CLEAN release zip of the tool (no logs, no settings, no test artifacts).
#   powershell -NoProfile -File make-zip.ps1            # zip what is in dist\
#   powershell -NoProfile -File make-zip.ps1 -Build     # run build-exe.ps1 first
[CmdletBinding()]
param([switch]$Build, [string]$Version = '')

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
if (-not $Version) {
    $vf = Join-Path $here 'version.txt'
    if (Test-Path -LiteralPath $vf) { $Version = ([string](Get-Content -LiteralPath $vf -Raw)).Trim() }
    if (-not $Version) { $Version = 'v0.0' }
}
$dist = Join-Path $here 'dist'
$outZip = Join-Path (Split-Path -Parent $here) ('CleanC-' + $Version + '-dist.zip')

if ($Build) {
    Write-Host 'building exe first...' -ForegroundColor Yellow
    & (Join-Path $here 'build-exe.ps1') | Out-Null
}
if (-not (Test-Path -LiteralPath (Join-Path $dist 'CleanC.exe'))) {
    Write-Host 'dist\CleanC.exe missing - run build-exe.ps1 first' -ForegroundColor Red
    exit 1
}

# stage a filtered copy so the zip never carries runtime state
$tmp = Join-Path $env:TEMP ('CleanC-zip-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$null = New-Item -ItemType Directory -Path $tmp -Force
Copy-Item -Path (Join-Path $dist '*') -Destination $tmp -Recurse -Force

$junk = @('clean-log.txt', 'selftest-result.txt', 'selftest.flag', 'settings.json', 'paths-preview.txt', 'CleanC.pdb')
foreach ($j in $junk) { Remove-Item -LiteralPath (Join-Path $tmp $j) -Force -ErrorAction SilentlyContinue }
foreach ($d in @('reports', 'backups', '_gen', '_shots')) { Remove-Item -LiteralPath (Join-Path $tmp $d) -Recurse -Force -ErrorAction SilentlyContinue }

if (Test-Path -LiteralPath $outZip) { Remove-Item -LiteralPath $outZip -Force }
Compress-Archive -Path (Join-Path $tmp '*') -DestinationPath $outZip -Force
Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue

Write-Host ''
Write-Host ('release zip: ' + $outZip) -ForegroundColor Green
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [System.IO.Compression.ZipFile]::OpenRead($outZip)
Write-Host ('entries: ' + $z.Entries.Count)
foreach ($e in $z.Entries) { Write-Host ('  {0,10:N0}  {1}' -f $e.Length, $e.FullName) }
$z.Dispose()
Write-Host ''
Write-Host 'Upload this zip to a GitHub Release (or hand it to someone as-is).' -ForegroundColor Cyan
