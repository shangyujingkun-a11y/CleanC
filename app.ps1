<#
  app.ps1 -- CleanC GUI v2 (WinForms).
  Double-click CleanC-GUI.cmd, or:
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1 -SelfTest

  All user visible text lives in ui-text.json (UTF-8); this file stays ASCII so Windows
  PowerShell 5.1 never mis-decodes it.
#>
[CmdletBinding()]
param([string]$Root = '', [switch]$SelfTest)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

# --- resolve the application folder: must work both as a .ps1 and as a PS2EXE-compiled exe ---
$script:StartLog = Join-Path $env:TEMP 'cleanc-start.log'
function Log-Start {
    param([string]$Message)
    try { Add-Content -LiteralPath $script:StartLog -Value ((Get-Date -Format 'HH:mm:ss') + '  ' + $Message) } catch { }
}
Log-Start ('--- start ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))

$cands = New-Object System.Collections.Generic.List[string]
if ($Root) { $cands.Add($Root) }
# compiled exe (PS2EXE): the running image is the exe itself. In a compiled script
# $MyInvocation.MyCommand.Definition holds the whole script text, so never use it.
try { $d = Split-Path -Parent ([System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName); if ($d) { $cands.Add($d) } } catch { }
# plain script: $MyInvocation.MyCommand.Path is the script file
try {
    $p = $MyInvocation.MyCommand.Path
    if ($p -and (Test-Path -LiteralPath $p -PathType Leaf)) { $cands.Add((Split-Path -Parent $p)) }
} catch { }
try { $d = Split-Path -Parent ([System.Reflection.Assembly]::GetEntryAssembly().Location); if ($d) { $cands.Add($d) } } catch { }
$cands.Add((Get-Location).Path)

$here = $null
foreach ($c in $cands) {
    Log-Start ('candidate: ' + $c)
    if ($c -and (Test-Path -LiteralPath (Join-Path $c 'CleanCEngine.ps1'))) { $here = $c; break }
}
if (-not $here) { foreach ($c in $cands) { if ($c) { $here = $c; break } } }
Log-Start ('using: ' + $here)

trap {
    Log-Start ('ERROR: ' + ($_ | Out-String))
    break
}

. (Join-Path $here 'CleanCEngine.ps1')
Log-Start 'engine loaded'

function Load-Utf8Json {
    param([string]$File)
    if (-not (Test-Path -LiteralPath $File)) { return $null }
    $raw = Get-Content -LiteralPath $File -Raw -Encoding UTF8
    if (-not $raw) { return $null }
    return ($raw | ConvertFrom-Json)
}

$ui = Load-Utf8Json -File (Join-Path $here 'ui-text.json')
if (-not $ui) { throw 'ui-text.json missing' }
$rules = Get-CleanRules -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
if (-not $rules -or $rules.Count -eq 0) { throw 'no rules loaded' }

$logPath = Join-Path $here 'clean-log.txt'
$setPath = Join-Path $here 'settings.json'
$reportDir = Join-Path $here 'reports'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

$flagTest = Join-Path $here 'selftest.flag'
if (Test-Path -LiteralPath $flagTest) { $SelfTest = [switch]$true }

$script:Master = @()
$script:Rendering = $false
$script:SortCol = 1
$script:SortAsc = $false

function Get-Settings {
    $s = Load-Utf8Json -File $setPath
    $out = @{ tier2 = $false; showDisabled = $false }
    if ($s) {
        if ($s.tier2 -eq $true) { $out.tier2 = $true }
        if ($s.showDisabled -eq $true) { $out.showDisabled = $true }
    }
    return $out
}
function Save-Settings {
    $o = [pscustomobject]@{ tier2 = $chkTier2.Checked; showDisabled = $chkShowDisabled.Checked }
    ($o | ConvertTo-Json) | Set-Content -LiteralPath $setPath -Encoding UTF8
}

[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.Text = $ui.title
$form.Size = New-Object System.Drawing.Size(1060, 700)
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)

$panel = New-Object System.Windows.Forms.Panel
$panel.Dock = 'Top'
$panel.Height = 120
$form.Controls.Add($panel)

$lblFree = New-Object System.Windows.Forms.Label
$lblFree.Location = New-Object System.Drawing.Point(12, 10)
$lblFree.Size = New-Object System.Drawing.Size(430, 22)
$panel.Controls.Add($lblFree)

$lblAdmin = New-Object System.Windows.Forms.Label
$lblAdmin.Location = New-Object System.Drawing.Point(450, 10)
$lblAdmin.Size = New-Object System.Drawing.Size(300, 22)
$panel.Controls.Add($lblAdmin)

$lblSel = New-Object System.Windows.Forms.Label
$lblSel.Location = New-Object System.Drawing.Point(760, 10)
$lblSel.Size = New-Object System.Drawing.Size(280, 22)
$panel.Controls.Add($lblSel)

$btnScan = New-Object System.Windows.Forms.Button
$btnScan.Text = $ui.btnScan
$btnScan.Location = New-Object System.Drawing.Point(12, 38)
$btnScan.Size = New-Object System.Drawing.Size(96, 28)
$panel.Controls.Add($btnScan)

$btnClean = New-Object System.Windows.Forms.Button
$btnClean.Text = $ui.btnClean
$btnClean.Location = New-Object System.Drawing.Point(114, 38)
$btnClean.Size = New-Object System.Drawing.Size(128, 28)
$panel.Controls.Add($btnClean)

$btnAll = New-Object System.Windows.Forms.Button
$btnAll.Text = $ui.btnAll
$btnAll.Location = New-Object System.Drawing.Point(250, 38)
$btnAll.Size = New-Object System.Drawing.Size(78, 28)
$panel.Controls.Add($btnAll)

$btnNone = New-Object System.Windows.Forms.Button
$btnNone.Text = $ui.btnNone
$btnNone.Location = New-Object System.Drawing.Point(334, 38)
$btnNone.Size = New-Object System.Drawing.Size(78, 28)
$panel.Controls.Add($btnNone)

$btnPaths = New-Object System.Windows.Forms.Button
$btnPaths.Text = $ui.btnPaths
$btnPaths.Location = New-Object System.Drawing.Point(420, 38)
$btnPaths.Size = New-Object System.Drawing.Size(100, 28)
$panel.Controls.Add($btnPaths)

$btnExport = New-Object System.Windows.Forms.Button
$btnExport.Text = $ui.btnExport
$btnExport.Location = New-Object System.Drawing.Point(526, 38)
$btnExport.Size = New-Object System.Drawing.Size(100, 28)
$panel.Controls.Add($btnExport)

$btnLog = New-Object System.Windows.Forms.Button
$btnLog.Text = $ui.btnLog
$btnLog.Location = New-Object System.Drawing.Point(632, 38)
$btnLog.Size = New-Object System.Drawing.Size(100, 28)
$panel.Controls.Add($btnLog)

$btnElevate = New-Object System.Windows.Forms.Button
$btnElevate.Text = $ui.btnElevate
$btnElevate.Location = New-Object System.Drawing.Point(870, 38)
$btnElevate.Size = New-Object System.Drawing.Size(160, 28)
$panel.Controls.Add($btnElevate)

$txtSearch = New-Object System.Windows.Forms.TextBox
$txtSearch.Location = New-Object System.Drawing.Point(12, 80)
$txtSearch.Size = New-Object System.Drawing.Size(300, 24)
$panel.Controls.Add($txtSearch)

$lblSearch = New-Object System.Windows.Forms.Label
$lblSearch.Text = $ui.lblSearch
$lblSearch.Location = New-Object System.Drawing.Point(318, 83)
$lblSearch.Size = New-Object System.Drawing.Size(70, 20)
$panel.Controls.Add($lblSearch)

$chkTier2 = New-Object System.Windows.Forms.CheckBox
$chkTier2.Text = $ui.chkTier2
$chkTier2.Location = New-Object System.Drawing.Point(392, 80)
$chkTier2.Size = New-Object System.Drawing.Size(260, 24)
$panel.Controls.Add($chkTier2)

$chkShowDisabled = New-Object System.Windows.Forms.CheckBox
$chkShowDisabled.Text = $ui.chkShowDisabled
$chkShowDisabled.Location = New-Object System.Drawing.Point(662, 80)
$chkShowDisabled.Size = New-Object System.Drawing.Size(240, 24)
$panel.Controls.Add($chkShowDisabled)

$list = New-Object System.Windows.Forms.ListView
$list.Dock = 'Fill'
$list.View = 'Details'
$list.CheckBoxes = $true
$list.FullRowSelect = $true
$list.GridLines = $false
$list.HideSelection = $false
$null = $list.Columns.Add($ui.colItem, 500)
$null = $list.Columns.Add($ui.colSize, 120)
$null = $list.Columns.Add($ui.colNote, 380)
$form.Controls.Add($list)
try {
    $list.GetType().GetProperty('DoubleBuffered', [System.Reflection.BindingFlags]'Instance,NonPublic').SetValue($list, $true)
} catch { }

$menu = New-Object System.Windows.Forms.ContextMenuStrip
$miOpen = $menu.Items.Add($ui.menuOpenFolder)
$miPaths = $menu.Items.Add($ui.menuPaths)
$miCopy = $menu.Items.Add($ui.menuCopyPath)
$list.ContextMenuStrip = $menu

$status = New-Object System.Windows.Forms.StatusStrip
$lblStatus = New-Object System.Windows.Forms.ToolStripStatusLabel
$lblStatus.Text = $ui.statusReady
$lblStatus.AutoSize = $false
$lblStatus.Width = 800
$status.Items.Add($lblStatus) | Out-Null
$bar = New-Object System.Windows.Forms.ProgressBar
$bar.Width = 220
$bar.Height = 16
$null = $status.Items.Add((New-Object System.Windows.Forms.ToolStripControlHost($bar)))
$form.Controls.Add($status)

function Update-FreeLabel {
    $free = Get-CleanFreeBytes -Drive 'C:'
    $d = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    $total = 0
    if ($d) { $total = [double]$d.Size }
    $lblFree.Text = ($ui.lblFree -f ([math]::Round($free / 1GB, 2)), ([math]::Round($total / 1GB, 0)))
    if ($isAdmin) { $lblAdmin.Text = $ui.adminYes } else { $lblAdmin.Text = $ui.adminNo }
}

function Update-SelLabel {
    $n = 0
    $mb = 0.0
    foreach ($m in $script:Master) {
        if ($m.Checked) { $n++; $mb += $m.MB }
    }
    $lblSel.Text = ($ui.statusSelected -f $n, [math]::Round($mb / 1024, 2))
}

function Render-List {
    $script:Rendering = $true
    $list.BeginUpdate()
    $list.Items.Clear()
    $flt = $txtSearch.Text.Trim()
    $arr = @($script:Master)
    if ($flt) {
        $arr = @($arr | Where-Object { $_.Label -like ('*' + $flt + '*') -or $_.Note -like ('*' + $flt + '*') -or $_.Id -like ('*' + $flt + '*') })
    }
    if ($script:SortCol -eq 1) {
        if ($script:SortAsc) { $arr = @($arr | Sort-Object MB) } else { $arr = @($arr | Sort-Object MB -Descending) }
    } else {
        if ($script:SortAsc) { $arr = @($arr | Sort-Object Label) } else { $arr = @($arr | Sort-Object Label -Descending) }
    }
    foreach ($m in $arr) {
        $item = New-Object System.Windows.Forms.ListViewItem($m.Label)
        $null = $item.SubItems.Add($m.SizeTxt)
        $null = $item.SubItems.Add($m.Note)
        $item.Tag = $m
        $item.Checked = $m.Checked
        $list.Items.Add($item) | Out-Null
    }
    $list.EndUpdate()
    $script:Rendering = $false
    Update-SelLabel
}

function Get-RulePathLines {
    param([object]$Rule)
    $lines = @()
    foreach ($t in (Resolve-CleanTargets -Rule $Rule)) {
        $reason = Test-CleanTargetSafe -Path $t -AllowOtherDrive ($Rule.allowOtherDrives -eq $true) -AllowJunction ($Rule.allowJunction -eq $true) -FileOp ($Rule.type -eq 'files')
        if ($reason) { $lines += ('  [skip: ' + $reason + ']  ' + $t) }
        else { $lines += ('  [ok]  ' + $t) }
    }
    if ($lines.Count -eq 0) { $lines += ('  [not installed]  ' + [Environment]::ExpandEnvironmentVariables([string]$Rule.path)) }
    return $lines
}

function Show-Rows {
    param([switch]$CheckedOnly)
    $rows = @()
    if ($CheckedOnly) { $rows = @($script:Master | Where-Object { $_.Checked }) } else { $rows = @($script:Master) }
    if ($rows.Count -eq 0) {
        $null = [System.Windows.Forms.MessageBox]::Show($ui.pathsNone, $ui.pathsTitle, 'OK', 'Information')
        return
    }
    $out = @()
    foreach ($m in $rows) {
        $out += ('### ' + $m.Label + '   [' + $m.SizeTxt + ']   ' + $m.Id)
        $out += (Get-RulePathLines -Rule $m.Rule)
        $out += ''
    }
    $file = Join-Path $here 'paths-preview.txt'
    $out | Set-Content -LiteralPath $file -Encoding UTF8
    Start-Process notepad.exe -ArgumentList ('"' + $file + '"')
}

function Export-Report {
    if ($script:Master.Count -eq 0) {
        $null = [System.Windows.Forms.MessageBox]::Show($ui.pathsNone, $ui.btnExport, 'OK', 'Information')
        return
    }
    if (-not (Test-Path -LiteralPath $reportDir)) { $null = New-Item -ItemType Directory -Path $reportDir -Force }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $file = Join-Path $reportDir ('clean-report-' + $stamp + '.csv')
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('item;sizeMB;tier;type;ruleId;firstPath')
    foreach ($m in ($script:Master | Sort-Object MB -Descending)) {
        $first = ''
        $tp = @(Resolve-CleanTargets -Rule $m.Rule)
        if ($tp.Count -gt 0) { $first = $tp[0] }
        $c1 = ([string]$m.Label) -replace ';', ','
        $lines.Add(('{0};{1};{2};{3};{4};{5}' -f $c1, $m.MB, $m.Rule.tier, $m.Rule.type, $m.Id, $first))
    }
    $lines | Set-Content -LiteralPath $file -Encoding UTF8
    $null = [System.Windows.Forms.MessageBox]::Show(($ui.exportDone -f $file), $ui.btnExport, 'OK', 'Information')
    Start-Process explorer.exe -ArgumentList ('/select,"' + $file + '"')
}

function Do-Scan {
    $btnScan.Enabled = $false
    $script:Master = @()
    $list.Items.Clear()
    $tiers = @(1)
    if ($chkTier2.Checked) { $tiers = @(1, 2) }
    $cand = @()
    foreach ($r in $rules) {
        if ($chkShowDisabled.Checked -ne $true -and $r.enabled -eq $false) { continue }
        if (-not ($tiers -contains [int]$r.tier)) { continue }
        $cand += $r
    }
    $bar.Maximum = [math]::Max($cand.Count, 1)
    $i = 0
    $totalMB = 0.0
    foreach ($r in $cand) {
        $i++
        $bar.Value = [math]::Min($i, $bar.Maximum)
        $label = [string]$r.desc
        if (-not $label) { $label = [string]$r.id }
        $lblStatus.Text = ($ui.statusScanning -f $label)
        [System.Windows.Forms.Application]::DoEvents()
        $m = Measure-CleanRule -Rule $r
        $sizeTxt = '-'
        if ($m.Known) { $sizeTxt = ('{0:N1} MB' -f $m.MB) }
        $typeTxt = [string]$r.type
        if ($ui.typeNames.PSObject.Properties[$typeTxt]) { $typeTxt = $ui.typeNames.$typeTxt }
        $note = ('tier {0} | {1}' -f $r.tier, $typeTxt)
        if ($r.enabled -eq $false) { $note = $note + ' | off' }
        $checked = $false
        if ([int]$r.tier -eq 1 -and $r.enabled -ne $false -and $m.Known -and $m.MB -gt 0) { $checked = $true }
        $script:Master += [pscustomobject]@{ Id = $r.id; Rule = $r; Label = $label; MB = [double]$m.MB; SizeTxt = $sizeTxt; Note = $note; Checked = $checked }
        if ($m.Known) { $totalMB += $m.MB }
    }
    Render-List
    $bar.Value = 0
    $lblStatus.Text = ($ui.statusDoneScan -f $cand.Count, ([math]::Round($totalMB / 1024, 2)))
    $btnScan.Enabled = $true
}

function Do-Clean {
    $sel = @($script:Master | Where-Object { $_.Checked })
    if ($sel.Count -eq 0) { return }
    $totalMB = 0.0
    foreach ($m in $sel) { $totalMB += $m.MB }
    $ans = [System.Windows.Forms.MessageBox]::Show(($ui.confirmMsg -f $sel.Count, [math]::Round($totalMB / 1024, 2)), $ui.confirmTitle, 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }

    $btnClean.Enabled = $false
    $btnScan.Enabled = $false
    $bar.Maximum = [math]::Max($sel.Count, 1)
    $i = 0
    $freedMB = 0.0
    $locked = 0
    $beforeGB = (Get-CleanFreeBytes -Drive 'C:') / 1GB
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add(('===== GUI cleanup {0} =====' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
    $lines.Add(('free before: {0:N2} GB' -f $beforeGB))
    foreach ($m in $sel) {
        $i++
        $bar.Value = [math]::Min($i, $bar.Maximum)
        $lblStatus.Text = ($ui.statusCleaning -f $m.Label)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $res = Invoke-CleanRule -Rule $m.Rule -Apply $true
            $freedMB += $res.FreedMB
            $locked += $res.Locked
            $m.MB = [double]$res.FreedMB
            $m.SizeTxt = ('-{0:N1} MB' -f $res.FreedMB)
            $st = ('freed {0:N1} MB' -f $res.FreedMB)
            if ($res.Locked -gt 0) { $st = $st + (' | locked {0}' -f $res.Locked) }
            if ($res.Note) { $st = $st + (' | ' + $res.Note) }
            $m.Note = $st
            $m.Checked = $false
            $lines.Add(('{0,10:N1} MB  {1}' -f $res.FreedMB, $m.Label))
        } catch {
            $lines.Add(('       ERR  {0}: {1}' -f $m.Label, $_.Exception.Message))
        }
    }
    $afterGB = (Get-CleanFreeBytes -Drive 'C:') / 1GB
    $lines.Add(('free after: {0:N2} GB' -f $afterGB))
    $lines | Add-Content -LiteralPath $logPath -Encoding UTF8
    Add-Content -LiteralPath $logPath -Value '' -Encoding UTF8
    Render-List
    $bar.Value = 0
    $lblStatus.Text = ($ui.statusDoneClean -f ([math]::Round(($afterGB - $beforeGB), 2)))
    Update-FreeLabel
    $btnClean.Enabled = $true
    $btnScan.Enabled = $true
    $msg = $ui.doneMsg -f ([math]::Round(($afterGB - $beforeGB), 2)), ([math]::Round($beforeGB, 2)), ([math]::Round($afterGB, 2)), $locked, $logPath
    $null = [System.Windows.Forms.MessageBox]::Show($msg, $ui.doneTitle, 'OK', 'Information')
}

$btnScan.Add_Click({ try { Do-Scan } catch { [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnClean.Add_Click({ try { Do-Clean } catch { [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnAll.Add_Click({ foreach ($m in $script:Master) { $m.Checked = $true }; Render-List })
$btnNone.Add_Click({ foreach ($m in $script:Master) { $m.Checked = $false }; Render-List })
$btnPaths.Add_Click({ try { Show-Rows -CheckedOnly } catch { [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnExport.Add_Click({ try { Export-Report } catch { [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnLog.Add_Click({
        if (Test-Path -LiteralPath $logPath) { Start-Process notepad.exe -ArgumentList ('"' + $logPath + '"') }
        else { $null = [System.Windows.Forms.MessageBox]::Show($ui.noLog, $ui.title, 'OK', 'Information') }
    })
$btnElevate.Add_Click({
        try {
            $psi = '-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $here 'app.ps1') + '"'
            Start-Process powershell.exe -ArgumentList $psi -Verb RunAs
            $form.Close()
        } catch {
            $null = [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error')
        }
    })
if ($isAdmin) { $btnElevate.Enabled = $false }

$txtSearch.Add_TextChanged({ try { Render-List } catch { } })
$chkTier2.Add_CheckedChanged({ Save-Settings })
$chkShowDisabled.Add_CheckedChanged({ Save-Settings })
$list.Add_ItemChecked({
        if ($script:Rendering) { return }
        try {
            $m = $_.Item.Tag
            if ($m) { $m.Checked = $_.Item.Checked }
            Update-SelLabel
        } catch { }
    })
$list.Add_ColumnClick({
        try {
            $c = $_.Column
            if ($c -eq $script:SortCol) { $script:SortAsc = -not $script:SortAsc } else { $script:SortCol = $c; $script:SortAsc = $false }
            Render-List
        } catch { }
    })
$miOpen.Add_Click({
        try {
            $sel = @($list.SelectedItems)
            if ($sel.Count -eq 0) { return }
            $m = $sel[0].Tag
            $tp = @(Resolve-CleanTargets -Rule $m.Rule)
            $p = ''
            if ($tp.Count -gt 0) { $p = $tp[0] }
            if ($p -and (Test-Path -LiteralPath $p)) { Start-Process explorer.exe -ArgumentList ('/select,"' + $p + '"') }
            elseif ($p) { Start-Process explorer.exe -ArgumentList (Split-Path -Parent $p) }
            else { $null = [System.Windows.Forms.MessageBox]::Show($ui.pathsNone, $ui.menuOpenFolder, 'OK', 'Information') }
        } catch { }
    })
$miPaths.Add_Click({ try { Show-Rows } catch { } })
$miCopy.Add_Click({
        try {
            $sel = @($list.SelectedItems)
            if ($sel.Count -eq 0) { return }
            $m = $sel[0].Tag
            $tp = @(Resolve-CleanTargets -Rule $m.Rule)
            if ($tp.Count -gt 0) { [System.Windows.Forms.Clipboard]::SetText(($tp -join "`r`n")) }
        } catch { }
    })
$form.Add_FormClosing({ try { Save-Settings } catch { } })

$st = Get-Settings
$chkTier2.Checked = $st.tier2
$chkShowDisabled.Checked = $st.showDisabled
Update-FreeLabel
Update-SelLabel

if ($SelfTest) {
    $script:Master += [pscustomobject]@{ Id = 'selftest'; Rule = $rules[0]; Label = 'selftest'; MB = 12.5; SizeTxt = '12.5 MB'; Note = 'tier 1'; Checked = $true }
    Render-List
    $n = 0
    foreach ($r in $rules) { $n++ }
    Write-Host ($ui.selfTestOk + ' rules=' + $n + ' rows=' + $list.Items.Count + ' columns=' + $list.Columns.Count + ' admin=' + $isAdmin + ' sel=' + $lblSel.Text)
    ('selftest ok rules=' + $n + ' rows=' + $list.Items.Count + ' columns=' + $list.Columns.Count + ' admin=' + $isAdmin + ' when=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')) | Set-Content -LiteralPath (Join-Path $here 'selftest-result.txt') -Encoding UTF8
    if (Test-Path -LiteralPath $flagTest) { Remove-Item -LiteralPath $flagTest -Force }
    $form.Dispose()
    exit 0
}

$null = $form.ShowDialog()
$form.Dispose()
