<#
  app.ps1 -- CleanC GUI v3 (WinForms, Dism++-style left navigation).
  Double-click CleanC-GUI.cmd, or:
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1
      powershell -NoProfile -ExecutionPolicy Bypass -File app.ps1 -SelfTest

  All user visible text lives in ui-text.json / rules.default.json / shaders.json / profiles.json
  (UTF-8). This file and page-*.ps1 stay ASCII so Windows PowerShell 5.1 never mis-decodes them.
#>
[CmdletBinding()]
param([string]$Root = '', [switch]$SelfTest, [switch]$ShaderDialog, [string]$ShotDir = '')

$ErrorActionPreference = 'Stop'
$script:StartLog = Join-Path $env:TEMP 'cleanc-start.log'
$script:BootSw = [System.Diagnostics.Stopwatch]::StartNew()
function Log-Start {
    param([string]$Message)
    try { Add-Content -LiteralPath $script:StartLog -Value ((Get-Date -Format 'HH:mm:ss') + ('  +{0,5}ms  ' -f $script:BootSw.ElapsedMilliseconds) + $Message) } catch { }
}
Log-Start ('--- start ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Log-Start 'boot: winforms assemblies loaded'
try {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public class DwmDark {
    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
"@
} catch { }
Log-Start 'boot: native helper compiled'

# --- resolve the application folder: must work both as a .ps1 and as a PS2EXE-compiled exe ---

[System.Windows.Forms.Application]::SetUnhandledExceptionMode([System.Windows.Forms.UnhandledExceptionMode]::CatchException)
[System.Windows.Forms.Application]::add_ThreadException({
    param($sender, $e)
    Log-Start ('UI exception: ' + $e.Exception.ToString())
})

$cands = New-Object System.Collections.Generic.List[string]
if ($Root) { $cands.Add($Root) }
try { $d = Split-Path -Parent ([System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName); if ($d) { $cands.Add($d) } } catch { }
try {
    $p = $MyInvocation.MyCommand.Path
    if ($p -and (Test-Path -LiteralPath $p -PathType Leaf)) { $cands.Add((Split-Path -Parent $p)) }
} catch { }
try { $d = Split-Path -Parent ([System.Reflection.Assembly]::GetEntryAssembly().Location); if ($d) { $cands.Add($d) } } catch { }
$cands.Add((Get-Location).Path)

$script:Here = $null
foreach ($c in $cands) {
    Log-Start ('candidate: ' + $c)
    if ($c -and (Test-Path -LiteralPath (Join-Path $c 'CleanCEngine.ps1'))) { $script:Here = $c; break }
}
if (-not $script:Here) { foreach ($c in $cands) { if ($c) { $script:Here = $c; break } } }
Log-Start ('using: ' + $script:Here)
$here = $script:Here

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

$script:Ui = Load-Utf8Json -File (Join-Path $here 'ui-text.json')
if (-not $script:Ui) { throw 'ui-text.json missing' }
$script:MissingUiKeys = New-Object System.Collections.Generic.List[string]

function T {
    param([string]$Key)
    $cur = $script:Ui
    foreach ($part in $Key.Split('.')) {
        if ($null -eq $cur) { break }
        $pp = $cur.PSObject.Properties[$part]
        if ($null -eq $pp) { $cur = $null; break }
        $cur = $pp.Value
    }
    if ($null -eq $cur) {
        if (-not $script:MissingUiKeys.Contains($Key)) { $script:MissingUiKeys.Add($Key) }
        return $Key
    }
    # TextBox / Label want CRLF; JSON strings carry plain LF.
    return (([string]$cur) -replace "(?<!`r)`n", "`r`n")
}

$script:Catalog = Get-CleanCatalog -DefaultFile (Join-Path $here 'rules.default.json') -LocalFile (Join-Path $here 'rules.local.json')
$script:Categories = @($script:Catalog.Categories)
$script:CleanRules = @($script:Catalog.Rules)
if ($script:CleanRules.Count -eq 0) { throw 'no rules loaded' }
if ($script:Categories.Count -eq 0) {
    $script:Categories = @([pscustomobject]@{ id = 'system'; name = 'system'; desc = '' })
    foreach ($r in $script:CleanRules) {
        if (-not ($script:Categories | Where-Object { $_.id -eq $r.category })) {
            $script:Categories += [pscustomobject]@{ id = [string]$r.category; name = [string]$r.category; desc = '' }
        }
    }
}
$script:ShaderItems = @(Get-CleanShaderItems -File (Join-Path $here 'shaders.json'))
$script:Profiles = @(Get-CleanProfiles -File (Join-Path $here 'profiles.json'))
Log-Start ('rules=' + $script:CleanRules.Count + ' categories=' + $script:Categories.Count + ' shaders=' + $script:ShaderItems.Count + ' profiles=' + $script:Profiles.Count)

$logPath = Join-Path $here 'clean-log.txt'
$setPath = Join-Path $here 'settings.json'
$reportDir = Join-Path $here 'reports'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

$flagTest = Join-Path $here 'selftest.flag'
if (Test-Path -LiteralPath $flagTest) { $SelfTest = [switch]$true }
Log-Start ('selftest flag found: ' + $SelfTest)

$script:Settings = @{ showDisabled = $false; theme = 'auto'; includeStore = $false; shaderTarget = '' }
function Get-Settings {
    $s = Load-Utf8Json -File $setPath
    if ($s) {
        if ($s.PSObject.Properties['showDisabled'] -and $s.showDisabled -eq $true) { $script:Settings.showDisabled = $true }
        if ($s.PSObject.Properties['theme'] -and $s.theme) { $script:Settings.theme = [string]$s.theme }
        if ($s.PSObject.Properties['includeStore'] -and $s.includeStore -eq $true) { $script:Settings.includeStore = $true }
        if ($s.PSObject.Properties['shaderTarget'] -and $s.shaderTarget) { $script:Settings.shaderTarget = [string]$s.shaderTarget }
    }
}
Get-Settings
function Save-Settings {
    $o = [pscustomobject]@{
        showDisabled = [bool]$script:Settings.showDisabled
        theme = [string]$script:Settings.theme
        includeStore = [bool]$script:Settings.includeStore
        shaderTarget = [string]$script:Settings.shaderTarget
    }
    try { ($o | ConvertTo-Json) | Set-Content -LiteralPath $setPath -Encoding UTF8 } catch { }
}

[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.Text = T 'title'
try {
    $verFile = Join-Path $here 'version.txt'
    if (Test-Path -LiteralPath $verFile) {
        $verTxt = ([string](Get-Content -LiteralPath $verFile -Raw)).Trim()
        if ($verTxt) { $form.Text = ($form.Text + '  ' + $verTxt) }
    }
} catch { }
$form.Size = New-Object System.Drawing.Size(1180, 760)
$form.MinimumSize = New-Object System.Drawing.Size(980, 620)
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)
$form.AutoScaleMode = 'None'

# window + taskbar icon: the compiled exe embeds the multi-size CleanC.ico, so Windows
# (and the Win11 taskbar) picks the right frame from the exe's icon group at every DPI.
# Setting Form.Icon would force one fixed 32px bitmap, which makes the taskbar icon
# blurry and smears the sparkle into a dot - only do that when running from source.
try {
    $script:IsBuiltExe = $false
    $exePath = ''
    try { $exePath = [System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName } catch { }
    if ($exePath -and ((Split-Path -Leaf $exePath) -ieq 'CleanC.exe')) { $script:IsBuiltExe = $true }
    if (-not $script:IsBuiltExe) {
        $icoFile = Join-Path $here 'CleanC.ico'
        if (Test-Path -LiteralPath $icoFile) {
            $form.Icon = New-Object System.Drawing.Icon($icoFile, 32, 32)
        } elseif ($exePath) {
            $form.Icon = [System.Drawing.Icon]::ExtractAssociatedIcon($exePath)
        }
    }
} catch { Log-Start ('icon: ' + $_.Exception.Message) }

# ---------------------------------------------------------------- layout skeleton
$script:Pal = @{}
$script:ThemeTimerOn = $false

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
        return @{ bg = '#1e1e1e'; panel = '#252526'; field = '#2d2d30'; fg = '#e6e6e6'; muted = '#9a9a9a'; border = '#454545'; btn = '#333337'; btnHover = '#3f3f46'; sel = '#0e639c'; selFg = '#ffffff'; head = '#2d2d30'; navActive = '#094771'; navActiveFg = '#ffffff'; accent = '#0e639c'; accentHover = '#1177bb'; danger = '#c586c0'; log = '#181818' }
    }
    return @{ bg = '#f3f3f3'; panel = '#ffffff'; field = '#ffffff'; fg = '#1a1a1a'; muted = '#666666'; border = '#cfcfcf'; btn = '#e9e9e9'; btnHover = '#f5f5f5'; sel = '#0078d7'; selFg = '#ffffff'; head = '#ececec'; navActive = '#cce4f7'; navActiveFg = '#004578'; accent = '#0067b8'; accentHover = '#0078d4'; danger = '#a31515'; log = '#ffffff' }
}

function Set-Status {
    param([string]$Text)
    try { $script:LblStatus.Text = $Text } catch { }
}
function Set-Progress {
    param([double]$Val, [double]$Max)
    if ($Max -gt 0) { $script:BarVal = [math]::Min(1.0, [math]::Max(0.0, $Val / $Max)) } else { $script:BarVal = 0 }
    try { $script:Bar.Invalidate() } catch { }
}
function Reset-Progress { $script:BarVal = 0; try { $script:Bar.Invalidate() } catch { } }
function Format-Size {
    param($MB)
    if ($null -eq $MB) { return '-' }
    $v = [double]$MB
    if ($v -lt 0) { return '-' }
    if ($v -ge 1024) { return ('{0:N2} GB' -f ($v / 1024)) }
    return ('{0:N1} MB' -f $v)
}
function Show-Msg {
    param([string]$Text, [string]$Kind = 'info')
    $icon = [System.Windows.Forms.MessageBoxIcon]::Information
    if ($Kind -eq 'warn') { $icon = [System.Windows.Forms.MessageBoxIcon]::Warning }
    if ($Kind -eq 'error') { $icon = [System.Windows.Forms.MessageBoxIcon]::Error }
    [void][System.Windows.Forms.MessageBox]::Show($form, $Text, $form.Text, [System.Windows.Forms.MessageBoxButtons]::OK, $icon)
}
function Show-Ask {
    param([string]$Text, [string]$Kind = 'question')
    $icon = [System.Windows.Forms.MessageBoxIcon]::Question
    if ($Kind -eq 'warn') { $icon = [System.Windows.Forms.MessageBoxIcon]::Warning }
    $r = [System.Windows.Forms.MessageBox]::Show($form, $Text, $form.Text, [System.Windows.Forms.MessageBoxButtons]::YesNo, $icon)
    return ($r -eq [System.Windows.Forms.DialogResult]::Yes)
}
function Open-Path {
    param([string]$Path)
    try {
        if ($Path -and (Test-Path -LiteralPath $Path)) { Start-Process -FilePath 'explorer.exe' -ArgumentList ('"' + $Path + '"') }
    } catch { }
}
$script:ThemedLists = New-Object System.Collections.Generic.List[object]
function Apply-ThemeLists {
    param($Pal)
    $n = $script:ThemedLists.Count
    for ($i = 0; $i -lt $n; $i++) {
        try {
            $lv = $script:ThemedLists[$i]
            $lv.BackColor = (CColor $Pal.field)
            $lv.ForeColor = (CColor $Pal.fg)
            $lv.Invalidate()
        } catch { }
    }
}
function Add-ComboTheme {
    param($Cmb)
    $Cmb.DrawMode = 'OwnerDrawFixed'
    $Cmb.Add_DrawItem({
            param($sender, $e)
            try {
                $e.DrawBackground()
                if ($e.Index -lt 0) { return }
                $bg = CColor $script:Pal.field
                $fg = CColor $script:Pal.fg
                $br = New-Object System.Drawing.SolidBrush($bg)
                $e.Graphics.FillRectangle($br, $e.Bounds)
                $br.Dispose()
                $txt = [string]$sender.Items[$e.Index]
                $tb = New-Object System.Drawing.SolidBrush($fg)
                $sf = New-Object System.Drawing.StringFormat
                $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
                $sf.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap
                $rect = New-Object System.Drawing.RectangleF(($e.Bounds.X + 4), $e.Bounds.Y, ($e.Bounds.Width - 6), $e.Bounds.Height)
                $e.Graphics.DrawString($txt, $sender.Font, $tb, $rect, $sf)
                $tb.Dispose()
                $sf.Dispose()
            } catch { $e.DrawDefault = $true }
        })
}
function Add-ListViewHeaderTheme {
    param($Lv)
    $script:ThemedLists.Add($Lv)
    try { $Lv.GetType().GetProperty('DoubleBuffered', [System.Reflection.BindingFlags]'Instance,NonPublic').SetValue($Lv, $true) } catch { }
    $Lv.OwnerDraw = $true
    $Lv.Add_DrawColumnHeader({
            param($sender, $e)
            try {
                $e.DrawDefault = $false
                $g = $e.Graphics
                $r = $e.Bounds
                $br = New-Object System.Drawing.SolidBrush($script:Pal.head)
                $g.FillRectangle($br, $r)
                $br.Dispose()
                $pen = New-Object System.Drawing.Pen($script:Pal.border)
                $g.DrawLine($pen, $r.Left, ($r.Bottom - 1), $r.Right, ($r.Bottom - 1))
                $pen.Dispose()
                $sf = New-Object System.Drawing.StringFormat
                $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
                $rect = New-Object System.Drawing.RectangleF(($r.X + 8), $r.Y, ($r.Width - 12), $r.Height)
                $tb = New-Object System.Drawing.SolidBrush($script:Pal.fg)
                $g.DrawString($e.Header.Text, $sender.Font, $tb, $rect, $sf)
                $tb.Dispose()
                $sf.Dispose()
            } catch { $e.DrawDefault = $true }
        })
    $Lv.Add_DrawItem({ param($sender, $e) $e.DrawDefault = $true })
    $Lv.Add_DrawSubItem({ param($sender, $e) $e.DrawDefault = $true })
}

function Apply-ThemeRecurse {
    param($Ctrl, $Pal, $Dark, $ParentBg)
    foreach ($c in @($Ctrl.Controls)) {
        try {
            $bg = $ParentBg
            if ($c -is [System.Windows.Forms.Panel]) {
                if ($c.Tag -eq 'header' -or $c.Tag -eq 'sidebar' -or $c.Tag -eq 'card' -or $c.Tag -eq 'status') { $bg = $Pal.panel; $c.BackColor = $bg }
                elseif ($c.Tag -eq 'field') { $bg = $Pal.field; $c.BackColor = $bg }
                elseif ($c -eq $script:Bar) { $c.BackColor = $Pal.border }
                else { $bg = $Pal.bg; $c.BackColor = $bg }
                $c.ForeColor = $Pal.fg
            } elseif ($c -is [System.Windows.Forms.Label]) {
                if ($c.Tag -eq 'muted') { $c.ForeColor = $Pal.muted } else { $c.ForeColor = $Pal.fg }
                $c.BackColor = $bg
            } elseif ($c -is [System.Windows.Forms.Button]) {
                $c.FlatStyle = 'Flat'
                $c.FlatAppearance.BorderSize = 1
                if ($c.Tag -eq 'nav') {
                    $c.BackColor = $Pal.bg; $c.ForeColor = $Pal.fg
                    $c.FlatAppearance.BorderColor = $Pal.bg
                    $c.FlatAppearance.MouseOverBackColor = $Pal.btnHover
                } elseif ($c.Tag -eq 'accent') {
                    $c.BackColor = $Pal.accent; $c.ForeColor = $Pal.selFg
                    $c.FlatAppearance.BorderColor = $Pal.accent
                    $c.FlatAppearance.MouseOverBackColor = $Pal.accentHover
                } else {
                    $c.BackColor = $Pal.btn; $c.ForeColor = $Pal.fg
                    $c.FlatAppearance.BorderColor = $Pal.border
                    $c.FlatAppearance.MouseOverBackColor = $Pal.btnHover
                }
            } elseif ($c -is [System.Windows.Forms.TextBox]) {
                $c.BackColor = $Pal.field; $c.ForeColor = $Pal.fg; $c.BorderStyle = 'FixedSingle'
                $bg = $Pal.field
            } elseif ($c -is [System.Windows.Forms.RichTextBox]) {
                $c.BackColor = $Pal.field; $c.ForeColor = $Pal.fg; $c.BorderStyle = 'FixedSingle'
                $bg = $Pal.field
            } elseif ($c -is [System.Windows.Forms.ComboBox]) {
            try { $c.Invalidate() } catch { }
                $c.BackColor = $Pal.field; $c.ForeColor = $Pal.fg; $c.FlatStyle = 'Flat'
                $bg = $Pal.bg
            } elseif ($c -is [System.Windows.Forms.CheckBox]) {
                $c.BackColor = $ParentBg; $c.ForeColor = $Pal.fg
                $bg = $ParentBg
            } elseif ($c -is [System.Windows.Forms.ListView]) {
                $c.BackColor = $Pal.field; $c.ForeColor = $Pal.fg
                $bg = $Pal.field
            }
        } catch { }
        if ($c.HasChildren -and -not ($c -is [System.Windows.Forms.ListView]) -and -not ($c -is [System.Windows.Forms.ComboBox])) {
            Apply-ThemeRecurse -Ctrl $c -Pal $Pal -Dark $Dark -ParentBg $bg
        }
    }
}

function Apply-Theme {
    param([switch]$Force)
    $swT = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $mode = [string]$script:Settings.theme
        $dark = $false
        if ($mode -eq 'dark') { $dark = $true } elseif ($mode -eq 'light') { $dark = $false } else { $dark = Get-SystemDark }
        if ($dark -eq $script:LastDark -and -not $Force) { return }
        $script:LastDark = $dark
        $script:LastDarkFlag = $dark
        $p = Get-ThemePalette -Dark $dark
        $script:Pal = $p
        $form.BackColor = (CColor $p.bg)
        $form.ForeColor = (CColor $p.fg)
        Apply-ThemeRecurse -Ctrl $form -Pal $p -Dark $dark -ParentBg (CColor $p.bg)
        Apply-ThemeLists -Pal $p
        try {
            $v = 0
            if ($dark) { $v = 1 }
            [void][DwmDark]::DwmSetWindowAttribute($form.Handle, 20, [ref]$v, 4)
        } catch { }
        try { $script:BarFill = CColor $p.accent; $script:Bar.Invalidate() } catch { }
        $script:NavRefresh = $true
        if ($script:PageName) { Update-NavStyle }
    } catch {
        Log-Start ('theme error: ' + $_.Exception.Message + ' STACK ' + $_.ScriptStackTrace)
    }
    Log-Start ('  (Apply-Theme ' + $swT.ElapsedMilliseconds + 'ms)')
}

# --- build the shell: header (top), sidebar (left), status (bottom), content (fill) ---
$header = New-Object System.Windows.Forms.Panel
$header.Tag = 'header'
$header.Dock = 'Top'
$header.Height = 60
$form.Controls.Add($header)

# app logo at the left of the header title (same C icon as the exe / taskbar)
$script:LogoBox = New-Object System.Windows.Forms.PictureBox
$script:LogoBox.Location = New-Object System.Drawing.Point(16, 8)
$script:LogoBox.Size = New-Object System.Drawing.Size(44, 44)
$script:LogoBox.SizeMode = [System.Windows.Forms.PictureBoxSizeMode]::StretchImage
$script:LogoBox.BackColor = [System.Drawing.Color]::Transparent
$script:LogoBox.TabStop = $false
try {
    $logoIco = Join-Path $here 'CleanC.ico'
    if (Test-Path -LiteralPath $logoIco) {
        $lic = New-Object System.Drawing.Icon($logoIco, 64, 64)
        $script:LogoBox.Image = $lic.ToBitmap()
    } else {
        $lexe = [System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $lic = [System.Drawing.Icon]::ExtractAssociatedIcon($lexe)
        if ($lic) { $script:LogoBox.Image = $lic.ToBitmap() }
    }
} catch { }
$header.Controls.Add($script:LogoBox)

$script:LblTitle = New-Object System.Windows.Forms.Label
$script:LblTitle.Text = T 'title'
$script:LblTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 14, [System.Drawing.FontStyle]::Bold)
$script:LblTitle.Location = New-Object System.Drawing.Point(70, 10)
$script:LblTitle.Size = New-Object System.Drawing.Size(420, 26)
$header.Controls.Add($script:LblTitle)

$script:LblSub = New-Object System.Windows.Forms.Label
$script:LblSub.Text = T 'subtitle'
$script:LblSub.Tag = 'muted'
$script:LblSub.Location = New-Object System.Drawing.Point(72, 36)
$script:LblSub.Size = New-Object System.Drawing.Size(520, 18)
$header.Controls.Add($script:LblSub)

$script:LblFree = New-Object System.Windows.Forms.Label
$script:LblFree.Text = ''
$script:LblFree.Tag = 'muted'
$script:LblFree.Size = New-Object System.Drawing.Size(300, 20)
$header.Controls.Add($script:LblFree)

$script:LblAdmin = New-Object System.Windows.Forms.Label
$script:LblAdmin.Text = ''
$script:LblAdmin.Size = New-Object System.Drawing.Size(200, 20)
$header.Controls.Add($script:LblAdmin)

$script:BtnElevate = New-Object System.Windows.Forms.Button
$script:BtnElevate.Text = T 'common.elevate'
$script:BtnElevate.Size = New-Object System.Drawing.Size(130, 26)
$script:BtnElevate.Add_Click({ Start-Elevated })
$header.Controls.Add($script:BtnElevate)

$script:Status = New-Object System.Windows.Forms.StatusStrip
$script:LblStatus = New-Object System.Windows.Forms.ToolStripStatusLabel
$script:LblStatus.Text = T 'status.ready'
$script:LblStatus.AutoSize = $false
$script:LblStatus.Width = 860
$script:LblStatus.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
$null = $script:Status.Items.Add($script:LblStatus)
$script:BarVal = 0
$script:Bar = New-Object System.Windows.Forms.Panel
$script:Bar.Width = 220
$script:Bar.Height = 12
$script:Bar.Add_Paint({
        param($sender, $e)
        try {
            $e.Graphics.Clear($script:Pal.border)
            if ($script:BarVal -gt 0) {
                $w = [int](($sender.Width - 2) * $script:BarVal)
                if ($w -gt 0) {
                    $br = New-Object System.Drawing.SolidBrush($script:BarFill)
                    $e.Graphics.FillRectangle($br, 1, 1, $w, ($sender.Height - 3))
                    $br.Dispose()
                }
            }
        } catch { }
    })
$script:BarTag = New-Object System.Windows.Forms.ToolStripControlHost($script:Bar)
$script:BarTag.Alignment = [System.Windows.Forms.ToolStripItemAlignment]::Right
$null = $script:Status.Items.Add($script:BarTag)
$form.Controls.Add($script:Status)

$sidebar = New-Object System.Windows.Forms.Panel
$sidebar.Tag = 'sidebar'
$sidebar.Dock = 'Left'
$sidebar.Width = 196
$form.Controls.Add($sidebar)

$script:LblVer = New-Object System.Windows.Forms.Label
$script:LblVer.Tag = 'muted'
$script:LblVer.Dock = 'Bottom'
$script:LblVer.Height = 34
$script:LblVer.TextAlign = [System.Drawing.ContentAlignment]::MiddleCenter
try {
    $vt = ''
    $vf = Join-Path $here 'version.txt'
    if (Test-Path -LiteralPath $vf) { $vt = ([string](Get-Content -LiteralPath $vf -Raw)).Trim() }
    $script:LblVer.Text = (T 'common.version') + ' ' + $vt
} catch { }
$sidebar.Controls.Add($script:LblVer)

$contentHost = New-Object System.Windows.Forms.Panel
$contentHost.Dock = 'Fill'
# WinForms docks in reverse z-order: a Fill control must sit at the LOWEST index so the
# edge-docked header / sidebar / status strip get their space first and Fill takes the rest.
$form.Controls.Clear()
$form.Controls.Add($contentHost)
$form.Controls.Add($sidebar)
$form.Controls.Add($script:Status)
$form.Controls.Add($header)

$script:PagePanels = @{}
$script:NavButtons = @{}
$script:PageName = ''
$script:LastDark = $null
$script:BarFill = [System.Drawing.Color]::FromArgb(255, 0, 120, 215)

function Update-NavStyle {
    if (-not $script:Pal -or -not $script:Pal.ContainsKey('bg')) { return }
    foreach ($k in $script:NavButtons.Keys) {
        $b = $script:NavButtons[$k]
        if ($k -eq $script:PageName) {
            $b.BackColor = (CColor $script:Pal.navActive)
            $b.ForeColor = (CColor $script:Pal.navActiveFg)
            $b.FlatAppearance.BorderColor = (CColor $script:Pal.navActive)
        } else {
            $b.BackColor = (CColor $script:Pal.bg)
            $b.ForeColor = (CColor $script:Pal.fg)
            $b.FlatAppearance.BorderColor = (CColor $script:Pal.bg)
        }
        $b.FlatAppearance.MouseOverBackColor = (CColor $script:Pal.btnHover)
    }
}

function Show-Page {
    param([string]$Name)
    if (-not $script:PagePanels.ContainsKey($Name)) { return }
    $swP = [System.Diagnostics.Stopwatch]::StartNew()
    $script:PageName = $Name
    foreach ($k in @($script:PagePanels.Keys)) {
        $script:PagePanels[$k].Visible = ($k -eq $Name)
    }
    Update-NavStyle
    Set-Status (T ('nav.' + $Name + '.desc'))
    Reset-Progress
    $fn = 'OnShowPage_' + $Name
    if (Test-Path -LiteralPath ('function:' + $fn)) { try { & $fn } catch { Log-Start ('page show error ' + $Name + ': ' + $_.Exception.Message) } }
    Log-Start ('  (Show-Page ' + $Name + ' ' + $swP.ElapsedMilliseconds + 'ms)')
}

function Start-Elevated {
    try {
        $exePath = ''
        try { $exePath = [System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName } catch { }
        if ($exePath -and $exePath -match '\.exe$') {
            Start-Process -FilePath $exePath -Verb RunAs
        } else {
            $ps = (Get-Process -Id $PID).Path
            if (-not $ps) { $ps = 'powershell.exe' }
            Start-Process -FilePath $ps -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"')) -Verb RunAs
        }
        $form.Close()
    } catch {
        Show-Msg (T 'msg.elevateFailed') 'error'
    }
}

function Update-HeaderInfo {
    $swH = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $d = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
        $free = 0.0; $total = 0.0
        if ($d) { $free = [double]$d.FreeSpace; $total = [double]$d.Size }
        $script:LblFree.Text = ((T 'common.freeC') -f ([math]::Round($free / 1GB, 2)), ([math]::Round($total / 1GB, 0)))
        if ($isAdmin) { $script:LblAdmin.Text = T 'common.adminYes' } else { $script:LblAdmin.Text = T 'common.adminNo' }
        $script:LblAdmin.Tag = 'muted'
        $script:BtnElevate.Visible = (-not $isAdmin)
        # right-align header items on resize
        $w = $header.ClientSize.Width
        $script:BtnElevate.Location = New-Object System.Drawing.Point(($w - 146), 17)
        $script:LblAdmin.Location = New-Object System.Drawing.Point(($w - 356), 20)
        $script:LblAdmin.Size = New-Object System.Drawing.Size(200, 20)
        $script:LblAdmin.TextAlign = [System.Drawing.ContentAlignment]::MiddleRight
        $script:LblFree.Location = New-Object System.Drawing.Point(($w - 620), 20)
        $script:LblFree.Size = New-Object System.Drawing.Size(250, 20)
        $script:LblFree.TextAlign = [System.Drawing.ContentAlignment]::MiddleRight
    } catch { }
    Log-Start ('  (Update-HeaderInfo ' + $swH.ElapsedMilliseconds + 'ms)')
}
$header.Add_Resize({ Update-HeaderInfo })
$form.Add_Shown({
        Log-Start 'form shown'
        Update-HeaderInfo
        Update-NavStyle
        try {
            if ($script:IsBuiltExe) {
                # WinForms would fall back to its generic wfc.ico; instead push our own frames
                # (24px plain C for the title bar, 64px for Alt+Tab) and leave the taskbar to
                # read the exe's multi-size icon group
                $icoPath = Join-Path $here 'CleanC.ico'
                if (Test-Path -LiteralPath $icoPath) {
                    $script:IconSmall = New-Object System.Drawing.Icon($icoPath, 24, 24)
                    $script:IconBig = New-Object System.Drawing.Icon($icoPath, 64, 64)
                    [void][DwmDark]::SendMessage($form.Handle, 0x0080, [IntPtr]0, $script:IconSmall.Handle)
                    [void][DwmDark]::SendMessage($form.Handle, 0x0080, [IntPtr]1, $script:IconBig.Handle)
                }
            }
        } catch { }
    })

$themeTimer = New-Object System.Windows.Forms.Timer
$themeTimer.Interval = 3000
$themeTimer.Add_Tick({ if ($script:Settings.theme -eq 'auto') { Apply-Theme } })
$themeTimer.Start()

# ---------------------------------------------------------------- pages (each dot-sourced file builds one page panel & handlers)
foreach ($pf in @('page-clean.ps1', 'page-shader.ps1', 'page-apps.ps1', 'page-drives.ps1', 'page-settings.ps1')) {
    $full = Join-Path $here $pf
    if (Test-Path -LiteralPath $full) {
        $t0 = $script:BootSw.ElapsedMilliseconds
        . $full
        Log-Start ('page ' + $pf + ' ' + ($script:BootSw.ElapsedMilliseconds - $t0) + 'ms')
    } else {
        Log-Start ('WARNING: page file missing: ' + $pf)
    }
}
Log-Start 'pages built'

# --- navigation buttons (after pages registered their panels) ---
$navKeys = @('clean', 'shader', 'apps', 'drives', 'settings')
$navY = 12
foreach ($nk in $navKeys) {
    $nb = New-Object System.Windows.Forms.Button
    $nb.Tag = 'nav'
    $nb.Text = '  ' + (T ('nav.' + $nk + '.title'))
    $nb.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
    $nb.FlatStyle = 'Flat'
    $nb.FlatAppearance.BorderSize = 0
    $nb.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10)
    $nb.Location = New-Object System.Drawing.Point(8, $navY)
    $nb.Size = New-Object System.Drawing.Size(180, 42)
    $nb.Anchor = 'Top,Left'
    $script:NavButtons[$nk] = $nb
    $nb.Add_Click([scriptblock]::Create("Show-Page '" + $nk + "'"))
    $sidebar.Controls.Add($nb)
    $navY += 46
}

function Set-NavButtonTexts {
    foreach ($nk in $navKeys) {
        $script:NavButtons[$nk].Text = '  ' + (T ('nav.' + $nk + '.title'))
    }
}

# ---------------------------------------------------------------- self test
if ($SelfTest) {
    $ok = $true
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $pageCount = 0
    if ($ShotDir) {
        try {
            $form.Show()
            Apply-Theme -Force
            [System.Windows.Forms.Application]::DoEvents()
            if (-not (Test-Path -LiteralPath $ShotDir)) { $null = New-Item -ItemType Directory -Path $ShotDir -Force }
            foreach ($nk in $navKeys) {
                if ($script:PagePanels.ContainsKey($nk)) {
                    Show-Page $nk
                    [System.Windows.Forms.Application]::DoEvents()
                    Start-Sleep -Milliseconds 150
                    [System.Windows.Forms.Application]::DoEvents()
                    $bmp = New-Object System.Drawing.Bitmap($form.Width, $form.Height)
                    $form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
                    $bmp.Save((Join-Path $ShotDir ('page-' + $nk + '.png')), [System.Drawing.Imaging.ImageFormat]::Png)
                    $bmp.Dispose()
                }
            }
        } catch { Log-Start ('shot error: ' + $_.Exception.Message) }
    }
    try {
        foreach ($nk in $navKeys) {
            if ($script:PagePanels.ContainsKey($nk)) { Show-Page $nk; $pageCount++; [System.Windows.Forms.Application]::DoEvents() }
        }
        Show-Page 'clean'
        Update-HeaderInfo
        Apply-Theme -Force
        [System.Windows.Forms.Application]::DoEvents()
    } catch {
        $ok = $false
        Log-Start ('selftest exception: ' + $_.Exception.ToString())
    }
    $rows = 0
    try { if ($script:CleanList) { $rows = $script:CleanList.Items.Count } } catch { }
    $res = ''
    if ($ok -and $script:MissingUiKeys.Count -eq 0) {
        $res = 'selftest ok rules=' + $script:CleanRules.Count + ' rows=' + $rows + ' categories=' + $script:Categories.Count + ' shaders=' + $script:ShaderItems.Count + ' profiles=' + $script:Profiles.Count + ' pages=' + $pageCount + ' admin=' + $isAdmin + ' ms=' + $sw.ElapsedMilliseconds
    } else {
        $res = 'selftest FAIL ok=' + $ok + ' missing=' + ($script:MissingUiKeys -join ',') + ' rows=' + $rows
    }
    Log-Start $res
    try { Set-Content -LiteralPath (Join-Path $here 'selftest-result.txt') -Value $res -Encoding UTF8 } catch { }
    try { $form.Dispose() } catch { }
    exit 0
}

if ($ShaderDialog) { Show-Page 'shader' } else { Show-Page 'clean' }
Apply-Theme -Force
Log-Start 'boot: theme applied, showing form'
[void]$form.ShowDialog()
