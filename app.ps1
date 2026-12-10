<#
  app.ps1 -- CleanC GUI v2 (WinForms).
  Double-click CleanC-GUI.cmd, or:
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1 -SelfTest

  All user visible text lives in ui-text.json (UTF-8); this file stays ASCII so Windows
  PowerShell 5.1 never mis-decodes it.
#>
[CmdletBinding()]
param([string]$Root = '', [switch]$SelfTest, [switch]$ShaderDialog)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
try {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public class DwmDark {
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
"@
} catch { }

# --- resolve the application folder: must work both as a .ps1 and as a PS2EXE-compiled exe ---
$script:StartLog = Join-Path $env:TEMP 'cleanc-start.log'
function Log-Start {
    param([string]$Message)
    try { Add-Content -LiteralPath $script:StartLog -Value ((Get-Date -Format 'HH:mm:ss') + '  ' + $Message) } catch { }
}
Log-Start ('--- start ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))

# An exception escaping a UI event handler otherwise takes the window down with no trace.
# Log it instead, so a broken handler shows up as a log line and not as "clicking does nothing".
[System.Windows.Forms.Application]::SetUnhandledExceptionMode([System.Windows.Forms.UnhandledExceptionMode]::CatchException)
[System.Windows.Forms.Application]::add_ThreadException({
    param($sender, $e)
    Log-Start ('UI exception: ' + $e.Exception.ToString())
})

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
Log-Start ('selftest flag found: ' + $SelfTest + '  (' + $flagTest + ')')

$script:Master = @()
$script:Rendering = $false
$script:SortCol = 1
$script:SortAsc = $false

function Get-Settings {
    $s = Load-Utf8Json -File $setPath
    $out = @{ tier2 = $false; showDisabled = $false; theme = 'auto' }
    if ($s) {
        if ($s.tier2 -eq $true) { $out.tier2 = $true }
        if ($s.showDisabled -eq $true) { $out.showDisabled = $true }
        if ($s.theme) { $out.theme = [string]$s.theme }
    }
    return $out
}
function Save-Settings {
    $token = 'auto'
    if ($cboTheme) {
        if ($cboTheme.SelectedIndex -eq 1) { $token = 'light' }
        elseif ($cboTheme.SelectedIndex -eq 2) { $token = 'dark' }
    }
    $o = [pscustomobject]@{ tier2 = $chkTier2.Checked; showDisabled = $chkShowDisabled.Checked; theme = $token }
    ($o | ConvertTo-Json) | Set-Content -LiteralPath $setPath -Encoding UTF8
}

[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.Text = $ui.title
try {
    $verFile = Join-Path $here 'version.txt'
    if (Test-Path -LiteralPath $verFile) {
        $verTxt = ([string](Get-Content -LiteralPath $verFile -Raw)).Trim()
        if ($verTxt) { $form.Text = ($form.Text + '  ' + $verTxt) }
    }
} catch { }
$form.Size = New-Object System.Drawing.Size(1060, 700)
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)

$panel = New-Object System.Windows.Forms.Panel
$panel.Dock = 'Top'
$panel.Height = 120
# NOTE: added to the form only AFTER the list. WinForms applies docking in reverse
# z-order (first added = docked last), so a Fill control added after a Top panel
# swallows the whole client area and the panel is painted over the first rows.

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

$btnShader = New-Object System.Windows.Forms.Button
$btnShader.Text = $ui.btnShader
$btnShader.Location = New-Object System.Drawing.Point(740, 38)
$btnShader.Size = New-Object System.Drawing.Size(120, 28)
$panel.Controls.Add($btnShader)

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
$chkShowDisabled.Size = New-Object System.Drawing.Size(210, 24)
$panel.Controls.Add($chkShowDisabled)

$lblTheme = New-Object System.Windows.Forms.Label
$lblTheme.Text = $ui.lblTheme
$lblTheme.Location = New-Object System.Drawing.Point(876, 84)
$lblTheme.Size = New-Object System.Drawing.Size(38, 20)
$panel.Controls.Add($lblTheme)

$cboTheme = New-Object System.Windows.Forms.ComboBox
$cboTheme.DropDownStyle = 'DropDownList'
$cboTheme.Location = New-Object System.Drawing.Point(914, 80)
$cboTheme.Size = New-Object System.Drawing.Size(110, 24)
[void]$cboTheme.Items.Add($ui.themeAuto)
[void]$cboTheme.Items.Add($ui.themeLight)
[void]$cboTheme.Items.Add($ui.themeDark)
$cboTheme.SelectedIndex = 0
$cboTheme.FlatStyle = 'Flat'
$panel.Controls.Add($cboTheme)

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
$form.Controls.Add($panel)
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
# native ProgressBar always paints light grey, which looks broken on a dark theme.
$script:BarMax = 1
$script:BarVal = 0
$script:BarBack = [System.Drawing.Color]::FromArgb(255, 51, 51, 51)
$script:BarFill = [System.Drawing.Color]::FromArgb(255, 0, 120, 215)
$bar = New-Object System.Windows.Forms.Panel
$bar.Width = 220
$bar.Height = 14
$bar.Add_Paint({
        param($sender, $e)
        $e.Graphics.Clear($script:BarBack)
        if ($script:BarMax -gt 0 -and $script:BarVal -gt 0) {
            $w = [int](($sender.Width - 2) * ($script:BarVal / $script:BarMax))
            if ($w -gt 0) {
                $br = New-Object System.Drawing.SolidBrush($script:BarFill)
                $e.Graphics.FillRectangle($br, 1, 1, $w, ($sender.Height - 3))
                $br.Dispose()
            }
        }
    })
$null = $status.Items.Add((New-Object System.Windows.Forms.ToolStripControlHost($bar)))
$form.Controls.Add($status)

# docking note: the list is added to the form BEFORE the panel / status strip on purpose.

# ---------------------------------------------------------------- theme
$script:ThemeApplied = $false
$script:LastDark = $null
$script:ComboBack = [System.Drawing.Color]::White
$script:ComboText = [System.Drawing.Color]::Black
$script:HeadColor = [System.Drawing.SystemColors]::Control
$script:BorderColor = [System.Drawing.SystemColors]::ControlDark
$script:TextColor = [System.Drawing.SystemColors]::ControlText

function CColor { param([string]$Hex) return [System.Drawing.ColorTranslator]::FromHtml($Hex) }

function Get-SystemDark {
    try {
        $v = (Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'AppsUseLightTheme' -ErrorAction Stop).AppsUseLightTheme
        return ([int]$v -eq 0)
    } catch { return $false }
}

function Get-ThemePalette {
    param([bool]$Dark)
    if ($Dark) {
        return @{ bg = '#1f1f1f'; panel = '#262626'; field = '#2b2b2b'; fg = '#e6e6e6'; muted = '#9e9e9e'; border = '#4a4a4a'; btn = '#333333'; btnHover = '#3f3f3f'; sel = '#0e639c'; head = '#343434'; log = '#171717' }
    }
    return @{ bg = '#f0f0f0'; panel = '#fafafa'; field = '#ffffff'; fg = '#1a1a1a'; muted = '#666666'; border = '#c8c8c8'; btn = '#e8e8e8'; btnHover = '#f2f2f2'; sel = '#0078d7'; head = '#e8e8e8'; log = '#ffffff' }
}

function Apply-Theme {
    param([switch]$Force)
    try {
        $idx = 0
        if ($cboTheme) { $idx = [int]$cboTheme.SelectedIndex }
        $dark = $false
        if ($idx -eq 2) { $dark = $true }
        elseif ($idx -eq 1) { $dark = $false }
        else { $dark = Get-SystemDark }
        if (-not $Force -and $script:ThemeApplied -and $script:LastDark -eq $dark) { return }
        $script:LastDark = $dark
        $script:ThemeApplied = $true

        $p = Get-ThemePalette -Dark $dark
        $cBg = CColor $p.bg; $cPanel = CColor $p.panel; $cField = CColor $p.field
        $cFg = CColor $p.fg; $cBtn = CColor $p.btn; $cBorder = CColor $p.border

        $script:HeadColor = CColor $p.head
        $script:BorderColor = CColor $p.border
        $script:TextColor = CColor $p.fg

        $form.BackColor = $cBg
        $form.ForeColor = $cFg
        $panel.BackColor = $cPanel

        foreach ($l in @($lblFree, $lblAdmin, $lblSel, $lblSearch, $lblTheme)) {
            $l.BackColor = $cPanel; $l.ForeColor = $cFg
        }
        foreach ($b in @($btnScan, $btnClean, $btnAll, $btnNone, $btnPaths, $btnExport, $btnLog, $btnShader, $btnElevate)) {
            $b.FlatStyle = 'Flat'
            $b.BackColor = $cBtn
            $b.ForeColor = $cFg
            $b.FlatAppearance.BorderColor = $cBorder
            $b.FlatAppearance.MouseOverBackColor = (CColor $p.btnHover)
        }
        $txtSearch.BackColor = $cField
        $txtSearch.ForeColor = $cFg
        $txtSearch.BorderStyle = 'FixedSingle'

        foreach ($c in @($chkTier2, $chkShowDisabled)) {
            $c.BackColor = $cPanel; $c.ForeColor = $cFg
        }
        $cboTheme.BackColor = $cField
        $cboTheme.ForeColor = $cFg
        $script:ComboBack = $cField
        $script:ComboText = $cFg
        $cboTheme.Invalidate()

        $list.BackColor = $cField
        $list.ForeColor = $cFg
        $list.Invalidate()

        $status.BackColor = $cPanel
        $status.ForeColor = $cFg
        $lblStatus.ForeColor = $cFg

        $menu.BackColor = $cPanel
        $menu.ForeColor = $cFg
        foreach ($it in $menu.Items) { $it.BackColor = $cPanel; $it.ForeColor = $cFg }

        # window title bar (Win10 2004+ / Win11)
        try {
            $v = 0
            if ($dark) { $v = 1 }
            [void][DwmDark]::DwmSetWindowAttribute($form.Handle, 20, [ref]$v, 4)
        } catch { }

        # themed progress bar colours
        if ($dark) {
            $script:BarBack = CColor '#333333'
            $script:BarFill = CColor '#0e639c'
        } else {
            $script:BarBack = CColor '#e8e8e8'
            $script:BarFill = CColor '#0078d7'
        }
        $bar.Invalidate()
    } catch {
        Log-Start ('theme error: ' + $_.Exception.Message)
    }
}

$list.OwnerDraw = $true
$list.Add_DrawColumnHeader({
        param($sender, $e)
        try {
            $e.DrawDefault = $false
            $g = $e.Graphics
            $r = $e.Bounds
            $br = New-Object System.Drawing.SolidBrush($script:HeadColor)
            $g.FillRectangle($br, $r)
            $br.Dispose()
            $pen = New-Object System.Drawing.Pen($script:BorderColor)
            $g.DrawLine($pen, $r.Left, ($r.Bottom - 1), $r.Right, ($r.Bottom - 1))
            $pen.Dispose()
            $sf = New-Object System.Drawing.StringFormat
            $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
            $rect = New-Object System.Drawing.RectangleF(($r.X + 8), $r.Y, ($r.Width - 12), $r.Height)
            $tb = New-Object System.Drawing.SolidBrush($script:TextColor)
            $g.DrawString($e.Header.Text, $sender.Font, $tb, $rect, $sf)
            $tb.Dispose()
            $sf.Dispose()
        } catch { $e.DrawDefault = $true }
    })
$list.Add_DrawItem({ param($sender, $e) $e.DrawDefault = $true })
$list.Add_DrawSubItem({ param($sender, $e) $e.DrawDefault = $true })

$themeTimer = New-Object System.Windows.Forms.Timer
$themeTimer.Interval = 3000
$themeTimer.Add_Tick({ if ($cboTheme.SelectedIndex -eq 0) { Apply-Theme } })
$themeTimer.Start()

function Fit-Columns {
    try {
        $w = $list.ClientSize.Width - 620
        if ($w -lt 120) { $w = 120 }
        if ($list.Columns.Count -ge 3 -and $list.Columns[2].Width -ne $w) { $list.Columns[2].Width = $w }
    } catch { }
}

function Set-BarMax {
    param([int]$Max)
    $script:BarMax = [math]::Max($Max, 1)
    $bar.Invalidate()
}
function Set-BarVal {
    param([int]$Val)
    $script:BarVal = $Val
    $bar.Invalidate()
}

function Update-FreeLabel {
    $free = Get-CleanFreeBytes -Drive 'C:'
    $d = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    $total = 0
    if ($d) { $total = [double]$d.Size }
    $lblFree.Text = ($ui.lblFree -f ([math]::Round($free / 1GB, 2)), ([math]::Round($total / 1GB, 0)))
    if ($isAdmin) { $lblAdmin.Text = $ui.adminYes } else { $lblAdmin.Text = $ui.adminNo }
}

# Grouped rules live only in the group row's .Children, so every consumer that works on
# "the rows the user can see" must flatten. Without this, checking a group never selects anything.
function Get-AllRows {
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($m in $script:Master) {
        if ($m.IsGroup) { foreach ($c in @($m.Children)) { $out.Add($c) } }
        else { $out.Add($m) }
    }
    return $out
}

# keep a group row's total in sync with its children (after a clean the sizes change)
function Sync-GroupTotals {
    foreach ($g in @($script:Master)) {
        if (-not $g.IsGroup) { continue }
        $sum = 0.0
        foreach ($c in @($g.Children)) { $sum += [double]$c.MB }
        $g.MB = $sum
        $g.SizeTxt = ('{0:N1} MB' -f $sum)
    }
}

function Update-SelLabel {
    $n = 0
    $mb = 0.0
    foreach ($m in @(Get-AllRows)) {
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
        $keep = @()
        foreach ($m in $arr) {
            if ($m.IsGroup) {
                $hit = @($m.Children | Where-Object { $_.Label -like ('*' + $flt + '*') -or $_.Id -like ('*' + $flt + '*') })
                if ($hit.Count -gt 0 -or $m.Label -like ('*' + $flt + '*')) { $keep += $m }
            } elseif ($m.Label -like ('*' + $flt + '*') -or $m.Note -like ('*' + $flt + '*') -or $m.Id -like ('*' + $flt + '*')) {
                $keep += $m
            }
        }
        $arr = $keep
    }
    if ($script:SortCol -eq 1) {
        if ($script:SortAsc) { $arr = @($arr | Sort-Object MB) } else { $arr = @($arr | Sort-Object MB -Descending) }
    } else {
        if ($script:SortAsc) { $arr = @($arr | Sort-Object Label) } else { $arr = @($arr | Sort-Object Label -Descending) }
    }
    if (-not $script:GroupFont) {
        $script:GroupFont = New-Object System.Drawing.Font($list.Font.FontFamily, $list.Font.Size, [System.Drawing.FontStyle]::Bold)
    }
    foreach ($m in $arr) {
        if ($m.IsGroup) {
            $open = ($m.Expanded -or $flt)
            $glyph = $ui.glyphClosed
            if ($open) { $glyph = $ui.glyphOpen }
            $item = New-Object System.Windows.Forms.ListViewItem(($glyph + ' ' + $m.Label))
            $null = $item.SubItems.Add($m.SizeTxt)
            $null = $item.SubItems.Add($m.Note)
            $item.Tag = $m
            $item.Checked = $m.Checked
            $item.Font = $script:GroupFont
            $list.Items.Add($item) | Out-Null
            if ($open) {
                $kids = @($m.Children)
                if ($flt) { $kids = @($kids | Where-Object { $_.Label -like ('*' + $flt + '*') -or $_.Id -like ('*' + $flt + '*') }) }
                foreach ($c in $kids) {
                    $ci = New-Object System.Windows.Forms.ListViewItem(('      ' + $ui.glyphChild + ' ' + $c.Label))
                    $null = $ci.SubItems.Add($c.SizeTxt)
                    $null = $ci.SubItems.Add($c.Note)
                    $ci.Tag = $c
                    $ci.Checked = $c.Checked
                    $list.Items.Add($ci) | Out-Null
                }
            }
            continue
        }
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
    if ($env:CLEANC_DUMP_LIST) {
        try {
            $dump = @()
            foreach ($it in $list.Items) {
                $tg = $it.Tag
                $dump += ('{0}|{1}|{2}|{3}|{4}|{5}' -f $it.Text, $it.SubItems[1].Text, $it.SubItems[2].Text, [bool]$tg.Checked, [bool]$tg.IsGroup, [string]$tg.Id)
            }
            $dump | Set-Content -LiteralPath $env:CLEANC_DUMP_LIST -Encoding UTF8
        } catch { }
    }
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
    if ($CheckedOnly) { $rows = @(@(Get-AllRows) | Where-Object { $_.Checked }) } else { $rows = @(@(Get-AllRows)) }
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
    foreach ($m in (@(Get-AllRows) | Sort-Object MB -Descending)) {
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
    Set-BarMax $cand.Count
    $i = 0
    $totalMB = 0.0
    $groupKids = @{}
    foreach ($r in $cand) {
        $i++
        Set-BarVal ([math]::Min($i, $script:BarMax))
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
        $gid = ''
        if ($r.PSObject.Properties['group'] -and $r.group) { $gid = [string]$r.group }
        if ($gid) {
            # child rows of a group: show where the cache actually lives instead of tier/type
            $show = [Environment]::ExpandEnvironmentVariables([string]$r.path)
            $show = $show.Replace($env:USERPROFILE, '~')
            if ($r.filter) { $show = $show + '\' + [string]$r.filter }
            $note = $show
        }
        $checked = $false
        if ([int]$r.tier -eq 1 -and $r.enabled -ne $false -and $m.Known -and $m.MB -gt 0) { $checked = $true }
        $row = [pscustomobject]@{ Id = $r.id; Rule = $r; Label = $label; MB = [double]$m.MB; SizeTxt = $sizeTxt; Note = $note; Checked = $checked; IsGroup = $false; GroupId = $gid; Children = $null; Expanded = $false }
        if ($gid) {
            if ($m.Known -and $m.MB -gt 0) {
                if (-not $groupKids.ContainsKey($gid)) { $groupKids[$gid] = New-Object System.Collections.ArrayList }
                $null = $groupKids[$gid].Add($row)
            }
        } else {
            $script:Master += $row
        }
        if ($m.Known) { $totalMB += $m.MB }
    }
    # one collapsed parent row per group; children only show when it is expanded
    foreach ($gid in @($groupKids.Keys)) {
        $kids = @($groupKids[$gid])
        if ($kids.Count -eq 0) { continue }
        $sum = 0.0
        foreach ($k in $kids) { $sum += $k.MB }
        $g = [pscustomobject]@{
            Id = ('group-' + $gid); Rule = $null; Label = $ui.groupShaders; MB = $sum
            SizeTxt = ('{0:N1} MB' -f $sum); Note = ($ui.groupNote -f $kids.Count)
            Checked = $false; IsGroup = $true; GroupId = $gid; Children = $kids
            Expanded = ($env:CLEANC_EXPAND_GROUPS -eq '1')
        }
        $script:Master = @($g) + $script:Master
    }
    Render-List
    Set-BarVal 0
    $lblStatus.Text = ($ui.statusDoneScan -f $cand.Count, ([math]::Round($totalMB / 1024, 2)))
    $btnScan.Enabled = $true
}

function Do-Clean {
    $sel = @(@(Get-AllRows) | Where-Object { $_.Checked })
    if ($sel.Count -eq 0) { return }
    $totalMB = 0.0
    foreach ($m in $sel) { $totalMB += $m.MB }
    $ans = [System.Windows.Forms.MessageBox]::Show(($ui.confirmMsg -f $sel.Count, [math]::Round($totalMB / 1024, 2)), $ui.confirmTitle, 'YesNo', 'Question')
    if ($ans -ne 'Yes') { return }

    $btnClean.Enabled = $false
    $btnScan.Enabled = $false
    Set-BarMax $sel.Count
    $i = 0
    $freedMB = 0.0
    $locked = 0
    $beforeGB = (Get-CleanFreeBytes -Drive 'C:') / 1GB
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add(('===== GUI cleanup {0} =====' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')))
    $lines.Add(('free before: {0:N2} GB' -f $beforeGB))
    foreach ($m in $sel) {
        $i++
        Set-BarVal ([math]::Min($i, $script:BarMax))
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
    Sync-GroupTotals
    $lines.Add(('free after: {0:N2} GB' -f $afterGB))
    $lines | Add-Content -LiteralPath $logPath -Encoding UTF8
    Add-Content -LiteralPath $logPath -Value '' -Encoding UTF8
    Render-List
    Set-BarVal 0
    $lblStatus.Text = ($ui.statusDoneClean -f ([math]::Round(($afterGB - $beforeGB), 2)))
    Update-FreeLabel
    $btnClean.Enabled = $true
    $btnScan.Enabled = $true
    $msg = $ui.doneMsg -f ([math]::Round(($afterGB - $beforeGB), 2)), ([math]::Round($beforeGB, 2)), ([math]::Round($afterGB, 2)), $locked, $logPath
    $null = [System.Windows.Forms.MessageBox]::Show($msg, $ui.doneTitle, 'OK', 'Information')
}

# Attach the themed header to any ListView (items stay native, the header needs owner-draw).
function Set-ListHeaderTheme {
    param($ListView)
    $ListView.OwnerDraw = $true
    $ListView.Add_DrawColumnHeader({
            param($sender, $e)
            try {
                $e.DrawDefault = $false
                $g = $e.Graphics
                $r = $e.Bounds
                $br = New-Object System.Drawing.SolidBrush($script:HeadColor)
                $g.FillRectangle($br, $r)
                $br.Dispose()
                $pen = New-Object System.Drawing.Pen($script:BorderColor)
                $g.DrawLine($pen, $r.Left, ($r.Bottom - 1), $r.Right, ($r.Bottom - 1))
                $pen.Dispose()
                $sf = New-Object System.Drawing.StringFormat
                $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
                $rect = New-Object System.Drawing.RectangleF(($r.X + 8), $r.Y, ($r.Width - 12), $r.Height)
                $tb = New-Object System.Drawing.SolidBrush($script:TextColor)
                $g.DrawString($e.Header.Text, $sender.Font, $tb, $rect, $sf)
                $tb.Dispose()
                $sf.Dispose()
            } catch { $e.DrawDefault = $true }
        })
    $ListView.Add_DrawItem({ param($sender, $e) $e.DrawDefault = $true })
    $ListView.Add_DrawSubItem({ param($sender, $e) $e.DrawDefault = $true })
}

function Show-ShaderDialog {
    $pal = Get-ThemePalette -Dark ([bool]$script:LastDark)
    $cBg = CColor $pal.bg; $cField = CColor $pal.field; $cFg = CColor $pal.fg
    $cBtn = CColor $pal.btn; $cBorder = CColor $pal.border

    $dlg = New-Object System.Windows.Forms.Form
    $dlg.Text = [string]$ui.dlgShaderTitle
    $dlg.ClientSize = New-Object System.Drawing.Size(880, 436)
    $dlg.StartPosition = 'CenterParent'
    $dlg.FormBorderStyle = 'FixedDialog'
    $dlg.MaximizeBox = $false
    $dlg.MinimizeBox = $false
    $dlg.BackColor = $cBg
    $dlg.ForeColor = $cFg
    $dlg.Font = $form.Font

    $lv = New-Object System.Windows.Forms.ListView
    $lv.View = 'Details'
    $lv.CheckBoxes = $true
    $lv.FullRowSelect = $true
    $lv.GridLines = $false
    $lv.HideSelection = $false
    $lv.Location = New-Object System.Drawing.Point(12, 12)
    $lv.Size = New-Object System.Drawing.Size(856, 300)
    $lv.BackColor = $cField
    $lv.ForeColor = $cFg
    $null = $lv.Columns.Add([string]$ui.colCache, 130)
    $null = $lv.Columns.Add([string]$ui.colState, 100)
    $null = $lv.Columns.Add([string]$ui.colSize, 100)
    $null = $lv.Columns.Add([string]$ui.colWhere, 520)
    $dlg.Controls.Add($lv)
    Set-ListHeaderTheme -ListView $lv

    $lblTarget = New-Object System.Windows.Forms.Label
    $lblTarget.Text = [string]$ui.lblTarget
    $lblTarget.Location = New-Object System.Drawing.Point(12, 330)
    $lblTarget.Size = New-Object System.Drawing.Size(92, 22)
    $lblTarget.BackColor = $cBg
    $lblTarget.ForeColor = $cFg
    $dlg.Controls.Add($lblTarget)

    $txtTarget = New-Object System.Windows.Forms.TextBox
    $txtTarget.Location = New-Object System.Drawing.Point(106, 327)
    $txtTarget.Size = New-Object System.Drawing.Size(636, 24)
    $txtTarget.BackColor = $cField
    $txtTarget.ForeColor = $cFg
    $txtTarget.BorderStyle = 'FixedSingle'
    $txtTarget.ReadOnly = $true
    $dlg.Controls.Add($txtTarget)

    $btnPick = New-Object System.Windows.Forms.Button
    $btnPick.Text = [string]$ui.btnPickFolder
    $btnPick.Location = New-Object System.Drawing.Point(752, 325)
    $btnPick.Size = New-Object System.Drawing.Size(116, 28)
    $dlg.Controls.Add($btnPick)

    $lblMsg = New-Object System.Windows.Forms.Label
    $lblMsg.Text = ''
    $lblMsg.Location = New-Object System.Drawing.Point(12, 360)
    $lblMsg.Size = New-Object System.Drawing.Size(856, 22)
    $lblMsg.BackColor = $cBg
    $lblMsg.ForeColor = $cFg
    $dlg.Controls.Add($lblMsg)

    $chkMerge = New-Object System.Windows.Forms.CheckBox
    $chkMerge.Text = [string]$ui.chkMerge
    $chkMerge.Location = New-Object System.Drawing.Point(12, 392)
    $chkMerge.Size = New-Object System.Drawing.Size(420, 24)
    $chkMerge.Checked = $true
    $chkMerge.BackColor = $cBg
    $chkMerge.ForeColor = $cFg
    $dlg.Controls.Add($chkMerge)

    $btnGo = New-Object System.Windows.Forms.Button
    $btnGo.Text = [string]$ui.btnStartMove
    $btnGo.Location = New-Object System.Drawing.Point(612, 392)
    $btnGo.Size = New-Object System.Drawing.Size(140, 30)
    $dlg.Controls.Add($btnGo)

    $btnClose = New-Object System.Windows.Forms.Button
    $btnClose.Text = [string]$ui.btnCloseDlg
    $btnClose.Location = New-Object System.Drawing.Point(762, 392)
    $btnClose.Size = New-Object System.Drawing.Size(106, 30)
    $dlg.Controls.Add($btnClose)

    foreach ($b in @($btnPick, $btnGo, $btnClose)) {
        $b.FlatStyle = 'Flat'
        $b.BackColor = $cBtn
        $b.ForeColor = $cFg
        $b.FlatAppearance.BorderColor = $cBorder
        $b.FlatAppearance.MouseOverBackColor = (CColor $pal.btnHover)
    }

    $script:ShLv = $lv; $script:ShTxt = $txtTarget; $script:ShMsg = $lblMsg
    $script:ShGo = $btnGo; $script:ShPick = $btnPick; $script:ShMerge = $chkMerge

    $script:ShRefresh = {
        $script:ShLv.Items.Clear()
        $common = ''
        foreach ($s in @(Get-CleanShaderCacheState)) {
            $st = [string]$ui.stMissing
            if ($s.Exists -and $s.IsLink) { $st = [string]$ui.stLinked }
            elseif ($s.Exists) { $st = [string]$ui.stLocal }
            $where = $s.Path
            if ($s.IsLink -and $s.Target) {
                $where = $s.Target
                $par = Split-Path -Parent $s.Target
                if ($par -and -not $common) { $common = $par }
            }
            $it = New-Object System.Windows.Forms.ListViewItem([string]$s.Name)
            $null = $it.SubItems.Add($st)
            $null = $it.SubItems.Add(('{0:N1} MB' -f $s.MB))
            $null = $it.SubItems.Add($where)
            $it.Tag = [string]$s.Name
            $it.Checked = ($s.Exists -and -not $s.IsLink)
            $null = $script:ShLv.Items.Add($it)
        }
        if (-not $script:ShTxt.Text) {
            if ($common) { $script:ShTxt.Text = $common } else { $script:ShTxt.Text = 'D:\' }
        }
        $script:ShMsg.Text = [string]$ui.shaderHint
    }

    $btnPick.Add_Click({
            try {
                $fb = New-Object System.Windows.Forms.FolderBrowserDialog
                $fb.Description = [string]$ui.pickFolderDesc
                if ($script:ShTxt.Text) { $fb.SelectedPath = $script:ShTxt.Text }
                if ($fb.ShowDialog() -eq 'OK') { $script:ShTxt.Text = $fb.SelectedPath }
            } catch { }
        })

    $btnGo.Add_Click({
            $tgt = $script:ShTxt.Text.Trim()
            if (-not $tgt) { return }
            $names = @()
            foreach ($it in $script:ShLv.CheckedItems) { if ($it.Tag) { $names += [string]$it.Tag } }
            if ($names.Count -eq 0) {
                $null = [System.Windows.Forms.MessageBox]::Show([string]$ui.moveNothing, $ui.dlgShaderTitle, 'OK', 'Information')
                return
            }
            $ans = [System.Windows.Forms.MessageBox]::Show(($ui.moveConfirm -f $tgt, $names.Count), $ui.dlgShaderTitle, 'YesNo', 'Question')
            if ($ans -ne 'Yes') { return }
            $script:ShGo.Enabled = $false
            $script:ShPick.Enabled = $false
            $script:ShMsg.Text = [string]$ui.moving
            [System.Windows.Forms.Application]::DoEvents()
            try {
                $lines = New-Object System.Collections.Generic.List[string]
                $moveArgs = @{ TargetRoot = $tgt; Only = $names; Apply = $true }
                if ($script:ShMerge.Checked) { $moveArgs['Merge'] = $true }
                foreach ($r in @(Move-CleanShaderCache @moveArgs)) {
                    $st = [string]$ui.stFailed
                    if ($r.Status -eq 'moved') { $st = [string]$ui.stMoved }
                    elseif ($r.Status -eq 'already') { $st = [string]$ui.stAlready }
                    elseif ($r.Status -eq 'skipped') { $st = [string]$ui.stSkipped }
                    $msg = ('{0}  [{1}]  {2}' -f $r.Name, $st, $r.Message)
                    $lines.Add($msg)
                }
                & $script:ShRefresh
                $script:ShMsg.Text = [string]$ui.movingDone
                $null = [System.Windows.Forms.MessageBox]::Show(($lines -join "`r`n"), $ui.dlgShaderTitle, 'OK', 'Information')
            } catch {
                Log-Start ('shader move error: ' + $_.Exception.Message)
                $null = [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error')
            }
            $script:ShGo.Enabled = $true
            $script:ShPick.Enabled = $true
        })

    $btnClose.Add_Click({ $dlg.Close() })
    try {
        $v = 0
        if ($script:LastDark) { $v = 1 }
        [void][DwmDark]::DwmSetWindowAttribute($dlg.Handle, 20, [ref]$v, 4)
    } catch { }

    & $script:ShRefresh
    $null = $dlg.ShowDialog($form)
    $dlg.Dispose()
}

$btnScan.Add_Click({ try { Do-Scan } catch { Log-Start ('scan error: ' + $_.Exception.Message + ' | ' + $_.ScriptStackTrace); [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnClean.Add_Click({ try { Do-Clean } catch { Log-Start ('clean error: ' + $_.Exception.Message + ' | ' + $_.ScriptStackTrace); [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnShader.Add_Click({ try { Show-ShaderDialog } catch { Log-Start ('shader dialog error: ' + $_.Exception.Message + ' | ' + $_.ScriptStackTrace); [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, $ui.errTitle, 'OK', 'Error') } })
$btnAll.Add_Click({ foreach ($m in @(Get-AllRows)) { $m.Checked = $true }; foreach ($g in @($script:Master)) { if ($g.IsGroup) { $g.Checked = $true } }; Update-SelLabel; Render-List })
$btnNone.Add_Click({ foreach ($m in @(Get-AllRows)) { $m.Checked = $false }; foreach ($g in @($script:Master)) { if ($g.IsGroup) { $g.Checked = $false } }; Update-SelLabel; Render-List })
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

$form.Add_Shown({
        Fit-Columns
        if ($ShaderDialog -or ($args -contains '-ShaderDialog')) {
            try { Show-ShaderDialog } catch { Log-Start ('shader dialog error: ' + $_.Exception.Message + ' | ' + $_.ScriptStackTrace) }
        }
    })
$form.Add_Resize({ Fit-Columns })
$txtSearch.Add_TextChanged({ try { Render-List } catch { } })
$chkTier2.Add_CheckedChanged({ Save-Settings })
$chkShowDisabled.Add_CheckedChanged({ Save-Settings })
$cboTheme.Add_SelectedIndexChanged({ Apply-Theme -Force; Save-Settings })
$list.Add_ItemChecked({
        if ($script:Rendering) { return }
        try {
            $m = $_.Item.Tag
            if (-not $m) { return }
            $script:Rendering = $true
            if ($m.IsGroup) {
                $v = [bool]$_.Item.Checked
                $m.Checked = $v
                foreach ($c in @($m.Children)) { $c.Checked = $v }
                foreach ($it in $list.Items) {
                    if ($it.Tag -and -not $it.Tag.IsGroup -and [string]$it.Tag.GroupId -eq [string]$m.GroupId) { $it.Checked = $v }
                }
            } else {
                $m.Checked = [bool]$_.Item.Checked
                $gid = [string]$m.GroupId
                if ($gid) {
                    $g = @($script:Master | Where-Object { $_.IsGroup -and [string]$_.GroupId -eq $gid }) | Select-Object -First 1
                    if ($g) {
                        $all = $true
                        foreach ($c in @($g.Children)) { if (-not $c.Checked) { $all = $false; break } }
                        $g.Checked = $all
                        foreach ($it in $list.Items) {
                            if ($it.Tag -and $it.Tag.IsGroup -and [string]$it.Tag.GroupId -eq $gid) { $it.Checked = $all }
                        }
                    }
                }
            }
        } catch { } finally { $script:Rendering = $false }
        Update-SelLabel
    })

$list.Add_MouseClick({
        try {
            $hit = $list.GetItemAt($_.X, $_.Y)
            if (-not $hit -or -not $hit.Tag -or -not $hit.Tag.IsGroup) { return }
            if (($_.X - $hit.Bounds.Left) -lt 26) { return }
            $hit.Tag.Expanded = (-not [bool]$hit.Tag.Expanded)
            $top = 0
            if ($list.TopItem) { $top = $list.TopItem.Index }
            Render-List
            if ($top -gt 0 -and $top -lt $list.Items.Count) { $list.EnsureVisible($top) }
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
if ($st.theme -eq 'light') { $cboTheme.SelectedIndex = 1 }
elseif ($st.theme -eq 'dark') { $cboTheme.SelectedIndex = 2 }
else { $cboTheme.SelectedIndex = 0 }
Apply-Theme -Force
Update-FreeLabel
Update-SelLabel

if ($SelfTest) {
    Log-Start 'selftest: building result'
    $script:Master += [pscustomobject]@{ Id = 'selftest'; Rule = $rules[0]; Label = 'selftest'; MB = 12.5; SizeTxt = '12.5 MB'; Note = 'tier 1'; Checked = $true }
    Log-Start 'selftest: master added'
    Render-List
    Log-Start 'selftest: rendered'
    $n = 0
    foreach ($r in $rules) { $n++ }
    Log-Start ('selftest: counted ' + $n)
    ('selftest ok rules=' + $n + ' rows=' + $list.Items.Count + ' columns=' + $list.Columns.Count + ' admin=' + $isAdmin + ' when=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')) | Set-Content -LiteralPath (Join-Path $here 'selftest-result.txt') -Encoding UTF8
    Log-Start 'selftest: result written'
    if (Test-Path -LiteralPath $flagTest) { Remove-Item -LiteralPath $flagTest -Force }
    Log-Start 'selftest: done, exiting'
    $form.Dispose()
    exit 0
}

$null = $form.ShowDialog()
$form.Dispose()
