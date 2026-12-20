# page-settings.ps1 -- settings & about page. Dot-sourced from app.ps1. ASCII only.

$pnlSettings = New-Object System.Windows.Forms.Panel
$pnlSettings.Dock = 'Fill'
$pnlSettings.Visible = $false
$contentHost.Controls.Add($pnlSettings)
$script:PagePanels['settings'] = $pnlSettings

$tbSettings = New-Object System.Windows.Forms.Panel
$tbSettings.Dock = 'Top'
$tbSettings.Height = 46
$tbSettings.Tag = 'card'
$pnlSettings.Controls.Add($tbSettings)

$lblSettingsTitle = New-Object System.Windows.Forms.Label
$lblSettingsTitle.Text = T 'settings.title'
$lblSettingsTitle.Font = $script:FontBoldBig
$lblSettingsTitle.Location = New-Object System.Drawing.Point(14, 10)
$lblSettingsTitle.Size = New-Object System.Drawing.Size(300, 26)
$tbSettings.Controls.Add($lblSettingsTitle)

$bodySettings = New-Object System.Windows.Forms.Panel
$bodySettings.Dock = 'Fill'
$bodySettings.AutoScroll = $true
$pnlSettings.Controls.Add($bodySettings)
$pnlSettings.Controls.SetChildIndex($bodySettings, 0)
$pnlSettings.Controls.SetChildIndex($tbSettings, 1)

$cardSettings = New-Object System.Windows.Forms.Panel
$cardSettings.Tag = 'card'
$cardSettings.Location = New-Object System.Drawing.Point(16, 14)
$cardSettings.Size = New-Object System.Drawing.Size(900, 610)
$cardSettings.Anchor = 'Top,Left,Right'
$bodySettings.Controls.Add($cardSettings)

$y = 16
$lblSetLook = New-Object System.Windows.Forms.Label
$lblSetLook.Text = T 'settings.secLook'
$lblSetLook.Font = $script:FontBold
$lblSetLook.Location = New-Object System.Drawing.Point(18, $y)
$lblSetLook.Size = New-Object System.Drawing.Size(300, 22)
$cardSettings.Controls.Add($lblSetLook)
$y += 30

$lblTheme = New-Object System.Windows.Forms.Label
$lblTheme.Tag = 'muted'
$lblTheme.Text = T 'settings.theme'
$lblTheme.Location = New-Object System.Drawing.Point(22, ($y + 3))
$lblTheme.Size = New-Object System.Drawing.Size(120, 20)
$cardSettings.Controls.Add($lblTheme)

$cmbTheme = New-Object System.Windows.Forms.ComboBox
$cmbTheme.DropDownStyle = 'DropDownList'
$cmbTheme.Location = New-Object System.Drawing.Point(150, $y)
$cmbTheme.Size = New-Object System.Drawing.Size(180, 24)
[void]$cmbTheme.Items.Add((T 'settings.themeAuto'))
[void]$cmbTheme.Items.Add((T 'settings.themeLight'))
[void]$cmbTheme.Items.Add((T 'settings.themeDark'))
$cardSettings.Controls.Add($cmbTheme)
$y += 38

$chkShowDisabled = New-Object System.Windows.Forms.CheckBox
$chkShowDisabled.Text = T 'settings.showDisabled'
$chkShowDisabled.Location = New-Object System.Drawing.Point(22, $y)
$chkShowDisabled.Size = New-Object System.Drawing.Size(600, 24)
$cardSettings.Controls.Add($chkShowDisabled)
$y += 40

$lblSetClean = New-Object System.Windows.Forms.Label
$lblSetClean.Text = T 'settings.secClean'
$lblSetClean.Font = $script:FontBold
$lblSetClean.Location = New-Object System.Drawing.Point(18, $y)
$lblSetClean.Size = New-Object System.Drawing.Size(300, 22)
$cardSettings.Controls.Add($lblSetClean)
$y += 30

$chkIncludeStore = New-Object System.Windows.Forms.CheckBox
$chkIncludeStore.Text = T 'settings.includeStore'
$chkIncludeStore.Location = New-Object System.Drawing.Point(22, $y)
$chkIncludeStore.Size = New-Object System.Drawing.Size(700, 24)
$cardSettings.Controls.Add($chkIncludeStore)
$y += 36

$lblSetAdmin = New-Object System.Windows.Forms.Label
$lblSetAdmin.Text = T 'settings.secAdmin'
$lblSetAdmin.Font = $script:FontBold
$lblSetAdmin.Location = New-Object System.Drawing.Point(18, $y)
$lblSetAdmin.Size = New-Object System.Drawing.Size(300, 22)
$cardSettings.Controls.Add($lblSetAdmin)
$y += 30

$lblAdminState = New-Object System.Windows.Forms.Label
$lblAdminState.Tag = 'muted'
$lblAdminState.Location = New-Object System.Drawing.Point(22, ($y + 4))
$lblAdminState.Size = New-Object System.Drawing.Size(520, 20)
$cardSettings.Controls.Add($lblAdminState)

$btnSetElevate = New-Object System.Windows.Forms.Button
$btnSetElevate.Text = T 'common.elevate'
$btnSetElevate.Location = New-Object System.Drawing.Point(560, $y)
$btnSetElevate.Size = New-Object System.Drawing.Size(150, 28)
$btnSetElevate.Add_Click({ Start-Elevated })
$cardSettings.Controls.Add($btnSetElevate)
$y += 40

$lblSetData = New-Object System.Windows.Forms.Label
$lblSetData.Text = T 'settings.secData'
$lblSetData.Font = $script:FontBold
$lblSetData.Location = New-Object System.Drawing.Point(18, $y)
$lblSetData.Size = New-Object System.Drawing.Size(300, 22)
$cardSettings.Controls.Add($lblSetData)
$y += 30

$btnOpenHere = New-Object System.Windows.Forms.Button
$btnOpenHere.Text = T 'settings.openHere'
$btnOpenHere.Location = New-Object System.Drawing.Point(22, $y)
$btnOpenHere.Size = New-Object System.Drawing.Size(150, 28)
$btnOpenHere.Add_Click({ Open-Path $here })
$cardSettings.Controls.Add($btnOpenHere)

$btnOpenLog = New-Object System.Windows.Forms.Button
$btnOpenLog.Text = T 'settings.openLog'
$btnOpenLog.Location = New-Object System.Drawing.Point(182, $y)
$btnOpenLog.Size = New-Object System.Drawing.Size(150, 28)
$btnOpenLog.Add_Click({
        if (Test-Path -LiteralPath $logPath) { try { Start-Process -FilePath 'notepad.exe' -ArgumentList ('"' + $logPath + '"') } catch { } }
        else { Show-Msg (T 'settings.noLog') 'info' }
    })
$cardSettings.Controls.Add($btnOpenLog)

$btnOpenReports = New-Object System.Windows.Forms.Button
$btnOpenReports.Text = T 'settings.openReports'
$btnOpenReports.Location = New-Object System.Drawing.Point(342, $y)
$btnOpenReports.Size = New-Object System.Drawing.Size(150, 28)
$btnOpenReports.Add_Click({
        if (-not (Test-Path -LiteralPath $reportDir)) { try { $null = New-Item -ItemType Directory -Path $reportDir -Force } catch { } }
        Open-Path $reportDir
    })
$cardSettings.Controls.Add($btnOpenReports)
$y += 46

$lblSetAbout = New-Object System.Windows.Forms.Label
$lblSetAbout.Text = T 'settings.secAbout'
$lblSetAbout.Font = $script:FontBold
$lblSetAbout.Location = New-Object System.Drawing.Point(18, $y)
$lblSetAbout.Size = New-Object System.Drawing.Size(300, 22)
$cardSettings.Controls.Add($lblSetAbout)
$y += 30

$txtAbout = New-Object System.Windows.Forms.TextBox
$txtAbout.Multiline = $true
$txtAbout.ReadOnly = $true
$txtAbout.ScrollBars = 'Vertical'
$txtAbout.Location = New-Object System.Drawing.Point(22, $y)
$txtAbout.Size = New-Object System.Drawing.Size(840, 120)
$txtAbout.Anchor = 'Top,Left,Right'
$txtAbout.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 8.5)
$cardSettings.Controls.Add($txtAbout)

$script:ThemeValues = @('auto', 'light', 'dark')
Add-ComboTheme -Cmb $cmbTheme

function Sync-SettingsPage {
    $t = [string]$script:Settings.theme
    $idx = 0
    if ($t -eq 'light') { $idx = 1 } elseif ($t -eq 'dark') { $idx = 2 }
    if ($cmbTheme.SelectedIndex -ne $idx) { $cmbTheme.SelectedIndex = $idx }
    $chkShowDisabled.Checked = ($script:Settings.showDisabled -eq $true)
    $chkIncludeStore.Checked = ($script:Settings.includeStore -eq $true)
    if ($isAdmin) { $lblAdminState.Text = T 'settings.adminYes' } else { $lblAdminState.Text = T 'settings.adminNo' }
    $btnSetElevate.Enabled = (-not $isAdmin)
    $txtAbout.Text = ((T 'settings.about') -f $script:CleanRules.Count, $script:ShaderItems.Count, $script:Profiles.Count, $here, $logPath)
}

$cmbTheme.Add_SelectedIndexChanged({
        if ($cmbTheme.SelectedIndex -lt 0) { return }
        $v = $script:ThemeValues[$cmbTheme.SelectedIndex]
        if ($v -eq [string]$script:Settings.theme) { return }
        $script:Settings.theme = $v
        Save-Settings
        Apply-Theme -Force
    })

$chkShowDisabled.Add_Click({
        $script:Settings.showDisabled = [bool]$chkShowDisabled.Checked
        Save-Settings
        try { Rebuild-CleanList } catch { }
    })

$chkIncludeStore.Add_Click({
        $script:Settings.includeStore = [bool]$chkIncludeStore.Checked
        Save-Settings
        try {
            $script:AppsList = @()
            $script:AppState = @{}
            Load-AppsList
        } catch { }
    })

function OnShowPage_settings {
    Sync-SettingsPage
    Update-HeaderInfo
}

Sync-SettingsPage
