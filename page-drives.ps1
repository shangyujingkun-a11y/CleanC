# page-drives.ps1 -- "Other drives" page: inspect non-system drive top folders, clean leftover
# templates (recycle bin, old installers, Steam downloading caches ...). Dot-sourced from app.ps1.

$script:Drives = @()
$script:DriveCurrent = ''
$script:DriveRules = @()
$script:DriveChecked = @{}
$script:DriveSizes = @{}
$script:DriveKnown = @{}
$script:DriveScanned = $false
$script:DriveRendering = $false
$script:DriveFolders = @()

$pnlDrives = New-Object System.Windows.Forms.Panel
$pnlDrives.Dock = 'Fill'
$pnlDrives.Visible = $false
$contentHost.Controls.Add($pnlDrives)
$script:PagePanels['drives'] = $pnlDrives

$tbDrives = New-Object System.Windows.Forms.Panel
$tbDrives.Dock = 'Top'
$tbDrives.Height = 46
$tbDrives.Tag = 'card'
$pnlDrives.Controls.Add($tbDrives)

$lblDrivesTitle = New-Object System.Windows.Forms.Label
$lblDrivesTitle.Text = T 'drives.title'
$lblDrivesTitle.Font = $script:FontBoldBig
$lblDrivesTitle.Location = New-Object System.Drawing.Point(14, 10)
$lblDrivesTitle.Size = New-Object System.Drawing.Size(300, 26)
$tbDrives.Controls.Add($lblDrivesTitle)

$pDrivesBtns = New-Object System.Windows.Forms.Panel
$pDrivesBtns.Dock = 'Right'
$pDrivesBtns.Width = 480
$tbDrives.Controls.Add($pDrivesBtns)

$lblDrivePick = New-Object System.Windows.Forms.Label
$lblDrivePick.Text = T 'drives.driveLabel'
$lblDrivePick.Tag = 'muted'
$lblDrivePick.Location = New-Object System.Drawing.Point(0, 14)
$lblDrivePick.Size = New-Object System.Drawing.Size(66, 20)
$pDrivesBtns.Controls.Add($lblDrivePick)

$cmbDrive = New-Object System.Windows.Forms.ComboBox
$cmbDrive.DropDownStyle = 'DropDownList'
$cmbDrive.Location = New-Object System.Drawing.Point(68, 10)
$cmbDrive.Size = New-Object System.Drawing.Size(230, 24)
$pDrivesBtns.Controls.Add($cmbDrive)

$btnDrvRefresh = New-Object System.Windows.Forms.Button
$btnDrvRefresh.Text = T 'drives.refresh'
$btnDrvRefresh.Location = New-Object System.Drawing.Point(306, 8)
$btnDrvRefresh.Size = New-Object System.Drawing.Size(70, 28)
$pDrivesBtns.Controls.Add($btnDrvRefresh)

$btnDrvScan = New-Object System.Windows.Forms.Button
$btnDrvScan.Text = T 'drives.scan'
$btnDrvScan.Location = New-Object System.Drawing.Point(380, 8)
$btnDrvScan.Size = New-Object System.Drawing.Size(96, 28)
$pDrivesBtns.Controls.Add($btnDrvScan)

$bodyDrives = New-Object System.Windows.Forms.Panel
$bodyDrives.Dock = 'Fill'
$pnlDrives.Controls.Add($bodyDrives)
$pnlDrives.Controls.SetChildIndex($bodyDrives, 0)
$pnlDrives.Controls.SetChildIndex($tbDrives, 1)

$foldPanel = New-Object System.Windows.Forms.Panel
$foldPanel.Dock = 'Left'
$foldPanel.Width = 400
$foldPanel.Tag = 'card'
$bodyDrives.Controls.Add($foldPanel)

$lblFoldCap = New-Object System.Windows.Forms.Label
$lblFoldCap.Text = T 'drives.foldersTitle'
$lblFoldCap.Font = $script:FontBold
$lblFoldCap.Dock = 'Top'
$lblFoldCap.Height = 34
$lblFoldCap.Padding = New-Object System.Windows.Forms.Padding(10, 8, 0, 0)
$foldPanel.Controls.Add($lblFoldCap)

$btnDrvOpen = New-Object System.Windows.Forms.Button
$btnDrvOpen.Text = T 'drives.openButton'
$btnDrvOpen.Dock = 'Bottom'
$btnDrvOpen.Height = 34
$btnDrvOpen.Add_Click({
        if ($script:DriveCurrent) {
            try { Start-Process -FilePath 'explorer.exe' -ArgumentList ($script:DriveCurrent + '\') } catch { }
        }
    })

$script:DriveFoldList = New-Object System.Windows.Forms.ListView
$script:DriveFoldList.Dock = 'Fill'
$script:DriveFoldList.View = 'Details'
$script:DriveFoldList.FullRowSelect = $true
$script:DriveFoldList.HideSelection = $false
$script:DriveFoldList.MultiSelect = $false
$script:DriveFoldList.BorderStyle = 'FixedSingle'
$null = $script:DriveFoldList.Columns.Add((T 'drives.colFolder'), 250)
$null = $script:DriveFoldList.Columns.Add((T 'drives.colSize'), 100, 'Right')
Add-ListViewHeaderTheme -Lv $script:DriveFoldList

$tplPanel = New-Object System.Windows.Forms.Panel
$tplPanel.Dock = 'Fill'
$tplPanel.Padding = New-Object System.Windows.Forms.Padding(8, 0, 0, 0)
$bodyDrives.Controls.Add($tplPanel)
$bodyDrives.Controls.SetChildIndex($tplPanel, 0)
$bodyDrives.Controls.SetChildIndex($foldPanel, 1)

$tplBar = New-Object System.Windows.Forms.Panel
$tplBar.Dock = 'Top'
$tplBar.Height = 38
$tplBar.Tag = 'card'
$tplPanel.Controls.Add($tplBar)

$lblTplCap = New-Object System.Windows.Forms.Label
$lblTplCap.Text = T 'drives.templatesTitle'
$lblTplCap.Font = $script:FontBold
$lblTplCap.Location = New-Object System.Drawing.Point(10, 9)
$lblTplCap.Size = New-Object System.Drawing.Size(420, 22)
$tplBar.Controls.Add($lblTplCap)

$btnTplClean = New-Object System.Windows.Forms.Button
$btnTplClean.Text = T 'clean.cleanButton'
$btnTplClean.Tag = 'accent'
$btnTplClean.Location = New-Object System.Drawing.Point(600, 5)
$btnTplClean.Size = New-Object System.Drawing.Size(120, 28)
$tplBar.Add_Resize({
        try {
            $w = $tplBar.ClientSize.Width
            if ($w -lt 300) { return }
            $btnTplClean.Left = $w - $btnTplClean.Width - 8
            $lblTplCap.Width = [math]::Max(120, $btnTplClean.Left - 16)
        } catch { }
    })
$btnTplClean.Add_Click({
        $sel = New-Object System.Collections.Generic.List[object]
        foreach ($r in $script:DriveRules) {
            if ($r.enabled -eq $false) { continue }
            if ($script:DriveChecked[[string]$r.id] -eq $true) { $sel.Add($r) }
        }
        if ($sel.Count -eq 0) { Show-Msg (T 'clean.noneSelected') 'info'; return }
        $est = 0.0; $caution = 0
        foreach ($r in $sel) {
            if ($script:DriveKnown[[string]$r.id] -eq $true) { $est += [double]$script:DriveSizes[[string]$r.id] }
            if ($r.risk -eq 'caution') { $caution++ }
        }
        $msg = (T 'drives.confirmClean') -f $script:DriveCurrent, $sel.Count, (Format-Size $est)
        if ($caution -gt 0) { $msg = $msg + "`r`n`r`n" + ((T 'clean.confirmCaution') -f $caution) }
        if (-not (Show-Ask $msg 'warn')) { return }
        $i = 0; $freed = 0.0; $locked = 0; $errors = 0
        $logLines = New-Object System.Collections.Generic.List[string]
        $logLines.Add('==== CleanC drive clean ' + $script:DriveCurrent + ' ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ====')
        foreach ($r in $sel) {
            $i++
            Set-Progress $i $sel.Count
            Set-Status ((T 'status.cleaningRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$r.desc)
            [System.Windows.Forms.Application]::DoEvents()
            try {
                $res = Invoke-CleanRule -Rule $r -Apply $true
                $freed += [double]$res.FreedMB
                $locked += [int]$res.Locked
                $logLines.Add(('[{0}] {1}  freed={2} MB  locked={3}  note={4}' -f [string]$r.id, [string]$r.desc, $res.FreedMB, $res.Locked, [string]$res.Note))
            } catch {
                $errors++
                $logLines.Add(('[{0}] ERROR {1}' -f [string]$r.id, $_.Exception.Message))
            }
        }
        Reset-Progress
        try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
        Update-HeaderInfo
        Start-DriveScan
        $done = (T 'drives.cleanDone') -f (Format-Size $freed), $locked
        if ($errors -gt 0) { $done += '  ' + ((T 'clean.doneErrors') -f $errors) }
        Show-Msg $done 'info'
    })
$tplBar.Controls.Add($btnTplClean)

$script:DriveTplList = New-Object System.Windows.Forms.ListView
$script:DriveTplList.Dock = 'Fill'
$script:DriveTplList.View = 'Details'
$script:DriveTplList.CheckBoxes = $true
$script:DriveTplList.FullRowSelect = $true
$script:DriveTplList.HideSelection = $false
$script:DriveTplList.BorderStyle = 'FixedSingle'
$null = $script:DriveTplList.Columns.Add((T 'drives.colItem'), 280)
$null = $script:DriveTplList.Columns.Add((T 'drives.colRisk'), 56)
$null = $script:DriveTplList.Columns.Add((T 'drives.colSize'), 86, 'Right')
$null = $script:DriveTplList.Columns.Add((T 'drives.colNote'), 200)
Add-ListViewHeaderTheme -Lv $script:DriveTplList

$tplPanel.Controls.Add($script:DriveTplList)
$tplPanel.Controls.SetChildIndex($tplBar, 1)
$tplPanel.Controls.SetChildIndex($script:DriveTplList, 0)
# order inside foldPanel / tplPanel: Fill list at lowest index, edges after
$foldPanel.Controls.Add($script:DriveFoldList)
$foldPanel.Controls.Add($btnDrvOpen)
$foldPanel.Controls.SetChildIndex($lblFoldCap, 2)
$foldPanel.Controls.SetChildIndex($btnDrvOpen, 1)
$foldPanel.Controls.SetChildIndex($script:DriveFoldList, 0)

function Update-DriveTplTotals {
    $selCount = 0; $sum = 0.0
    foreach ($r in $script:DriveRules) {
        $id = [string]$r.id
        if ($script:DriveChecked[$id] -eq $true -and $r.enabled -ne $false) {
            $selCount++
            if ($script:DriveKnown[$id] -eq $true) { $sum += [double]$script:DriveSizes[$id] }
        }
    }
    Set-Status ((T 'drives.statusSummary') -f $script:DriveCurrent, $selCount, (Format-Size $sum))
}

function Open-DriveSelection {
    param([int]$Index)
    if ($Index -lt 0 -or $Index -ge $script:Drives.Count) { return }
    $d = $script:Drives[$Index]
    $script:DriveCurrent = [string]$d.Drive
    $script:DriveRules = @(Expand-CleanDriveRules -Rules $script:CleanRules -Drive $script:DriveCurrent)
    $script:DriveChecked = @{}
    $script:DriveSizes = @{}
    $script:DriveKnown = @{}
    $script:DriveScanned = $false
    $script:DriveRendering = $true
    $script:DriveTplList.BeginUpdate()
    try {
        $script:DriveTplList.Items.Clear()
        foreach ($r in $script:DriveRules) {
            $id = [string]$r.id
            $row = New-Object System.Windows.Forms.ListViewItem([string]$r.desc)
            $row.Tag = $r
            [void]$row.SubItems.Add((T ('risk.' + [string]$r.risk)))
            [void]$row.SubItems.Add('')
            [void]$row.SubItems.Add([string]$r.detail)
            [void]$script:DriveTplList.Items.Add($row)
            $on = ($r.enabled -ne $false) -and ($r.defaultCheck -eq $true)
            $script:DriveChecked[$id] = $on
            if ($on) { $row.Checked = $true }
            if ($r.enabled -eq $false) { $row.ForeColor = (CColor $script:Pal.muted) }
        }
    } finally {
        $script:DriveTplList.EndUpdate()
        $script:DriveRendering = $false
    }
    # top-level folders (names only; sizes come from the scan button)
    $script:DriveFolders = @(Get-CleanDriveFolders -Drive $script:DriveCurrent)
    $script:DriveFoldList.BeginUpdate()
    try {
        $script:DriveFoldList.Items.Clear()
        foreach ($f in $script:DriveFolders) {
            $row = New-Object System.Windows.Forms.ListViewItem((Split-Path -Leaf $f))
            $row.Tag = $f
            [void]$row.SubItems.Add('')
            [void]$script:DriveFoldList.Items.Add($row)
        }
    } finally { $script:DriveFoldList.EndUpdate() }
    Update-DriveTplTotals
}

function Load-DriveCombo {
    $all = @(Get-CleanFixedDrives)
    $script:Drives = @($all | Where-Object { ([string]$_.Drive).ToUpperInvariant() -ne 'C:' })
    $cmbDrive.BeginUpdate()
    try {
        $cmbDrive.Items.Clear()
        foreach ($d in $script:Drives) {
            $txt = [string]$d.Drive + '  ' + [string]$d.Label + '   ' + ((T 'drives.itemFmt') -f $d.FreeGB, $d.TotalGB)
            [void]$cmbDrive.Items.Add($txt)
        }
    } finally { $cmbDrive.EndUpdate() }
    if ($script:Drives.Count -eq 0) {
        Set-Status (T 'drives.noDrives')
        $script:DriveCurrent = ''
        $script:DriveTplList.Items.Clear()
        $script:DriveFoldList.Items.Clear()
        $script:DriveRules = @()
        return
    }
    $cmbDrive.SelectedIndex = 0
    Open-DriveSelection -Index 0
}

function Start-DriveScan {
    if (-not $script:DriveCurrent) { return }
    $rules = @($script:DriveRules | Where-Object { $_.enabled -ne $false })
    $total = $rules.Count + @($script:DriveFolders).Count
    if ($total -eq 0) { return }
    $i = 0
    Set-Status (T 'status.scanning')
    foreach ($r in $rules) {
        $i++
        Set-Progress $i $total
        Set-Status ((T 'status.scanningRule') + ' ' + $i + '/' + $total + '  ' + [string]$r.desc)
        [System.Windows.Forms.Application]::DoEvents()
        $id = [string]$r.id
        try {
            $m = Measure-CleanRule -Rule $r
            $script:DriveSizes[$id] = [double]$m.MB
            $script:DriveKnown[$id] = [bool]$m.Known
        } catch {
            $script:DriveSizes[$id] = 0.0
            $script:DriveKnown[$id] = $false
        }
    }
    # update template rows in place
    foreach ($row in @($script:DriveTplList.Items)) {
        $r = $row.Tag
        $id = [string]$r.id
        if ($script:DriveKnown[$id] -eq $true) { $row.SubItems[2].Text = Format-Size $script:DriveSizes[$id] }
        elseif ($script:DriveScanned) { $row.SubItems[2].Text = '-' }
    }
    # measure top-level folders
    $fi = 0
    foreach ($row in @($script:DriveFoldList.Items)) {
        $fi++
        $i++
        Set-Progress $i $total
        Set-Status ((T 'status.scanningRule') + ' ' + $i + '/' + $total + '  ' + [string]$row.Text)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $b = Get-CleanBytes ([string]$row.Tag)
            if ($b -ge 0) { $row.SubItems[1].Text = Format-Size ($b / 1MB) }
        } catch { }
    }
    $script:DriveScanned = $true
    Reset-Progress
    Update-DriveTplTotals
    [System.Windows.Forms.Application]::DoEvents()
}

$cmbDrive.Add_SelectedIndexChanged({
        if ($script:DriveRendering) { return }
        try { Open-DriveSelection -Index $cmbDrive.SelectedIndex } catch { Log-Start ('drive select error: ' + $_.Exception.Message) }
    })
$btnDrvRefresh.Add_Click({ Load-DriveCombo })
$btnDrvScan.Add_Click({ Start-DriveScan })

$script:DriveTplList.Add_ItemCheck({
        param($sender, $e)
        if ($script:DriveRendering) { return }
        try {
            if ($null -eq $e.Item -or $null -eq $e.Item.Tag) { return }
            $script:DriveChecked[[string]$e.Item.Tag.id] = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
            Update-DriveTplTotals
        } catch { }
    })

Add-ComboTheme -Cmb $cmbDrive

function OnShowPage_drives {
    if ($script:Drives.Count -eq 0) { Load-DriveCombo }
    else { Update-DriveTplTotals }
    Update-HeaderInfo
}
