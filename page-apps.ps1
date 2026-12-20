# page-apps.ps1 -- "Software & data" page: installed software list, per-app cache cleanup,
# and per-app data folder migration (junction). Dot-sourced from app.ps1. ASCII only.

$script:AppsList = @()
$script:AppsRendering = $false
$script:AppCurrent = $null
$script:AppState = @{}
$script:AppRuleChecked = @{}
$script:AppMigChecked = @{}
$script:AppRuleSizes = @{}
$script:AppRuleKnown = @{}
$script:AppRuleScanned = $false

$pnlApps = New-Object System.Windows.Forms.Panel
$pnlApps.Dock = 'Fill'
$pnlApps.Visible = $false
$contentHost.Controls.Add($pnlApps)
$script:PagePanels['apps'] = $pnlApps

$tbApps = New-Object System.Windows.Forms.Panel
$tbApps.Dock = 'Top'
$tbApps.Height = 46
$tbApps.Tag = 'card'
$pnlApps.Controls.Add($tbApps)

$lblAppsTitle = New-Object System.Windows.Forms.Label
$lblAppsTitle.Text = T 'apps.title'
$lblAppsTitle.Font = $script:FontBoldBig
$lblAppsTitle.Location = New-Object System.Drawing.Point(14, 10)
$lblAppsTitle.Size = New-Object System.Drawing.Size(320, 26)
$tbApps.Controls.Add($lblAppsTitle)

$pAppsBtns = New-Object System.Windows.Forms.Panel
$pAppsBtns.Dock = 'Right'
$pAppsBtns.Width = 470
$tbApps.Controls.Add($pAppsBtns)

$lblAppSearch = New-Object System.Windows.Forms.Label
$lblAppSearch.Text = T 'clean.search'
$lblAppSearch.Tag = 'muted'
$lblAppSearch.Location = New-Object System.Drawing.Point(0, 14)
$lblAppSearch.Size = New-Object System.Drawing.Size(44, 20)
$pAppsBtns.Controls.Add($lblAppSearch)

$txtAppSearch = New-Object System.Windows.Forms.TextBox
$txtAppSearch.Location = New-Object System.Drawing.Point(46, 10)
$txtAppSearch.Size = New-Object System.Drawing.Size(130, 24)
$pAppsBtns.Controls.Add($txtAppSearch)

$chkAppStore = New-Object System.Windows.Forms.CheckBox
$chkAppStore.Text = T 'apps.includeStore'
$chkAppStore.Location = New-Object System.Drawing.Point(186, 11)
$chkAppStore.Size = New-Object System.Drawing.Size(180, 22)
$pAppsBtns.Controls.Add($chkAppStore)

$btnAppReload = New-Object System.Windows.Forms.Button
$btnAppReload.Text = T 'apps.reload'
$btnAppReload.Location = New-Object System.Drawing.Point(372, 8)
$btnAppReload.Size = New-Object System.Drawing.Size(90, 28)
$pAppsBtns.Controls.Add($btnAppReload)

$bodyApps = New-Object System.Windows.Forms.Panel
$bodyApps.Dock = 'Fill'
$pnlApps.Controls.Add($bodyApps)
$pnlApps.Controls.SetChildIndex($bodyApps, 0)
$pnlApps.Controls.SetChildIndex($tbApps, 1)

$script:AppsView = New-Object System.Windows.Forms.ListView
$script:AppsView.Dock = 'Fill'
$script:AppsView.View = 'Details'
$script:AppsView.FullRowSelect = $true
$script:AppsView.HideSelection = $false
$script:AppsView.MultiSelect = $false
$script:AppsView.BorderStyle = 'FixedSingle'
$null = $script:AppsView.Columns.Add((T 'apps.colName'), 240)
$null = $script:AppsView.Columns.Add((T 'apps.colVersion'), 86)
$null = $script:AppsView.Columns.Add((T 'apps.colProfile'), 150)
$null = $script:AppsView.Columns.Add((T 'apps.colSource'), 90)
Add-ListViewHeaderTheme -Lv $script:AppsView
$bodyApps.Controls.Add($script:AppsView)

$detailApps = New-Object System.Windows.Forms.Panel
$detailApps.Dock = 'Right'
$detailApps.Width = 420
$detailApps.Tag = 'card'
$bodyApps.Controls.Add($detailApps)

$lblAppName = New-Object System.Windows.Forms.Label
$lblAppName.Text = T 'apps.selectHint'
$lblAppName.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10.5, [System.Drawing.FontStyle]::Bold)
$lblAppName.Location = New-Object System.Drawing.Point(12, 8)
$lblAppName.Size = New-Object System.Drawing.Size(396, 24)
$detailApps.Controls.Add($lblAppName)

$lblAppMeta = New-Object System.Windows.Forms.Label
$lblAppMeta.Tag = 'muted'
$lblAppMeta.Text = ''
$lblAppMeta.Location = New-Object System.Drawing.Point(12, 34)
$lblAppMeta.Size = New-Object System.Drawing.Size(396, 18)
$detailApps.Controls.Add($lblAppMeta)

$lblAppPath = New-Object System.Windows.Forms.Label
$lblAppPath.Tag = 'muted'
$lblAppPath.Text = ''
$lblAppPath.Location = New-Object System.Drawing.Point(12, 54)
$lblAppPath.Size = New-Object System.Drawing.Size(396, 32)
$detailApps.Controls.Add($lblAppPath)

$lblCleanCap = New-Object System.Windows.Forms.Label
$lblCleanCap.Text = T 'apps.capClean'
$lblCleanCap.Font = $script:FontBold
$lblCleanCap.Location = New-Object System.Drawing.Point(12, 92)
$lblCleanCap.Size = New-Object System.Drawing.Size(180, 22)
$detailApps.Controls.Add($lblCleanCap)

$btnAppScan = New-Object System.Windows.Forms.Button
$btnAppScan.Text = T 'common.scan'
$btnAppScan.Location = New-Object System.Drawing.Point(206, 88)
$btnAppScan.Size = New-Object System.Drawing.Size(90, 26)
$btnAppScan.Enabled = $false
$detailApps.Controls.Add($btnAppScan)

$btnAppClean = New-Object System.Windows.Forms.Button
$btnAppClean.Text = T 'clean.cleanButton'
$btnAppClean.Tag = 'accent'
$btnAppClean.Location = New-Object System.Drawing.Point(302, 88)
$btnAppClean.Size = New-Object System.Drawing.Size(106, 26)
$btnAppClean.Enabled = $false
$detailApps.Controls.Add($btnAppClean)

$script:AppCleanList = New-Object System.Windows.Forms.ListView
$script:AppCleanList.View = 'Details'
$script:AppCleanList.CheckBoxes = $true
$script:AppCleanList.FullRowSelect = $true
$script:AppCleanList.HideSelection = $false
$script:AppCleanList.BorderStyle = 'FixedSingle'
$script:AppCleanList.Location = New-Object System.Drawing.Point(12, 120)
$script:AppCleanList.Size = New-Object System.Drawing.Size(396, 160)
$script:AppCleanList.Anchor = 'Top,Left,Right'
$null = $script:AppCleanList.Columns.Add((T 'apps.colRule'), 238)
$null = $script:AppCleanList.Columns.Add((T 'clean.colSize'), 76, 'Right')
$null = $script:AppCleanList.Columns.Add((T 'apps.colState'), 62)
Add-ListViewHeaderTheme -Lv $script:AppCleanList
$detailApps.Controls.Add($script:AppCleanList)

$lblMigCap = New-Object System.Windows.Forms.Label
$lblMigCap.Text = T 'apps.capMigrate'
$lblMigCap.Font = $script:FontBold
$lblMigCap.Location = New-Object System.Drawing.Point(12, 288)
$lblMigCap.Size = New-Object System.Drawing.Size(396, 22)
$detailApps.Controls.Add($lblMigCap)

$script:AppMigList = New-Object System.Windows.Forms.ListView
$script:AppMigList.View = 'Details'
$script:AppMigList.CheckBoxes = $true
$script:AppMigList.FullRowSelect = $true
$script:AppMigList.HideSelection = $false
$script:AppMigList.BorderStyle = 'FixedSingle'
$script:AppMigList.Location = New-Object System.Drawing.Point(12, 314)
$script:AppMigList.Size = New-Object System.Drawing.Size(396, 104)
$script:AppMigList.Anchor = 'Top,Left,Right'
$null = $script:AppMigList.Columns.Add((T 'apps.colDir'), 160)
$null = $script:AppMigList.Columns.Add((T 'apps.colDesc'), 144)
$null = $script:AppMigList.Columns.Add((T 'apps.colState'), 76)
Add-ListViewHeaderTheme -Lv $script:AppMigList
$detailApps.Controls.Add($script:AppMigList)

$btnAppMigrate = New-Object System.Windows.Forms.Button
$btnAppMigrate.Text = T 'apps.btnMigrate'
$btnAppMigrate.Location = New-Object System.Drawing.Point(12, 428)
$btnAppMigrate.Size = New-Object System.Drawing.Size(140, 28)
$btnAppMigrate.Enabled = $false
$detailApps.Controls.Add($btnAppMigrate)

$lblMigTarget = New-Object System.Windows.Forms.Label
$lblMigTarget.Tag = 'muted'
$lblMigTarget.Text = ''
$lblMigTarget.Location = New-Object System.Drawing.Point(160, 434)
$lblMigTarget.Size = New-Object System.Drawing.Size(248, 20)
$detailApps.Controls.Add($lblMigTarget)

$txtAppNote = New-Object System.Windows.Forms.TextBox
$txtAppNote.Multiline = $true
$txtAppNote.ReadOnly = $true
$txtAppNote.ScrollBars = 'Vertical'
$txtAppNote.Location = New-Object System.Drawing.Point(12, 464)
$txtAppNote.Size = New-Object System.Drawing.Size(396, 150)
$txtAppNote.Anchor = 'Top,Bottom,Left,Right'
$txtAppNote.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 8)
$detailApps.Controls.Add($txtAppNote)

function Get-AppSteamGameFlag {
    param($App)
    $hay = Get-CleanAppHaystack -App $App
    if ($hay.Contains('\steam\steam\games\')) { return $true }
    if ($hay.Contains('steamapps\common')) { return $true }
    if ($hay.Contains('steamapps\downloading')) { return $true }
    if ($hay.Contains('steamapps\workshop')) { return $true }
    return $false
}

function Update-AppMigTargetLabel {
    $root = [string]$script:Settings.appMigrateRoot
    if ($root) { $lblMigTarget.Text = ((T 'apps.migRoot') + ' ' + $root) } else { $lblMigTarget.Text = T 'apps.migRootUnset' }
}

function Rebuild-AppsList {
    $script:AppsRendering = $true
    $script:AppsView.BeginUpdate()
    try {
        $script:AppsView.Items.Clear()
        $q = $txtAppSearch.Text.Trim().ToLowerInvariant()
        $count = 0
        foreach ($app in $script:AppsList) {
            if ($q) {
                $hay = ([string]$app.Name + ' ' + [string]$app.Publisher + ' ' + [string]$app.InstallLocation).ToLowerInvariant()
                if (-not $hay.Contains($q)) { continue }
            }
            $row = New-Object System.Windows.Forms.ListViewItem([string]$app.Name)
            $row.Tag = $app
            [void]$row.SubItems.Add([string]$app.Version)
            $profTxt = T 'apps.noProfile'
            if ($app.Profile) { $profTxt = [string]$app.Profile.name } else { $profTxt = T 'apps.profileGeneric' }
            [void]$row.SubItems.Add($profTxt)
            $srcTxt = T 'apps.sourceRegistry'
            if ($app.Source -eq 'store') { $srcTxt = T 'apps.sourceStore' }
            elseif ($app.Source -eq 'detect') { $srcTxt = T 'apps.sourceDetect' }
            [void]$row.SubItems.Add($srcTxt)
            [void]$script:AppsView.Items.Add($row)
            $count++
        }
        Set-Status ((T 'apps.loaded') -f $count, $script:AppsList.Count)
    } catch {
        Log-Start ('apps rebuild error: ' + $_.Exception.Message)
    } finally {
        $script:AppsView.EndUpdate()
        $script:AppsRendering = $false
    }
}

function Load-AppsList {
    Set-Status (T 'apps.loading')
    [System.Windows.Forms.Application]::DoEvents()
    $apps = @()
    try {
        $apps = @(Get-CleanSoftwareList -Profiles $script:Profiles -IncludeStore:($script:Settings.includeStore -eq $true))
    } catch {
        Log-Start ('software list error: ' + $_.Exception.Message)
    }
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($a in $apps) {
        if (-not $a.Profile -and $a.Source -ne 'store') {
            if (Get-AppSteamGameFlag -App $a) { continue }
        }
        if ($a.Source -eq 'detect') { continue }
        $out.Add($a)
    }
    $script:AppsList = @($out | Sort-Object @{ Expression = { ([string]$_.Name).ToLowerInvariant() } })
    $script:AppState = @{}
    Rebuild-AppsList
}

function Get-AppRulesFor {
    param($App)
    if (-not $App) { return $null }
    $key = [string]$App.Id
    if ($script:AppState.ContainsKey($key)) { return $script:AppState[$key] }
    $rules = New-Object System.Collections.Generic.List[object]
    $mig = New-Object System.Collections.Generic.List[object]
    $generic = $false
    $dirs = @()
    if ($App.Profile) {
        foreach ($r in @(Get-CleanProfileCleanRules -Profile $App.Profile)) { $rules.Add($r) }
        foreach ($m in @(Get-CleanProfileMigrateList -Profile $App.Profile)) { $mig.Add($m) }
    } else {
        $generic = $true
        $g = Get-CleanGenericAppInfo -App $App
        foreach ($r in @($g.CleanRules)) { $rules.Add($r) }
        foreach ($m in @($g.MigrateDirs)) { $mig.Add($m) }
        $dirs = @($g.Dirs)
    }
    $st = @{ Rules = @($rules); Migrate = @($mig); Generic = $generic; Dirs = $dirs }
    $script:AppState[$key] = $st
    return $st
}

function Update-AppDetail {
    param($App)
    $script:AppRuleChecked = @{}
    $script:AppMigChecked = @{}
    $script:AppRuleSizes = @{}
    $script:AppRuleKnown = @{}
    $script:AppRuleScanned = $false
    $script:AppCurrent = $App
    $script:AppCleanList.Items.Clear()
    $script:AppMigList.Items.Clear()
    if (-not $App) {
        $lblAppName.Text = T 'apps.selectHint'
        $lblAppMeta.Text = ''
        $lblAppPath.Text = ''
        $txtAppNote.Text = ''
        $btnAppScan.Enabled = $false
        $btnAppClean.Enabled = $false
        $btnAppMigrate.Enabled = $false
        Update-AppMigTargetLabel
        return
    }
    $lblAppName.Text = [string]$App.Name
    $lblAppMeta.Text = ((T 'apps.metaFmt') -f [string]$App.Publisher, [string]$App.Version)
    if ($App.InstallLocation) { $lblAppPath.Text = ((T 'apps.pathFmt') -f [string]$App.InstallLocation) } else { $lblAppPath.Text = T 'apps.pathUnknown' }
    $st = Get-AppRulesFor -App $App
    $notes = New-Object System.Collections.Generic.List[string]
    if ($st.Generic) {
        if ($App.Profile) { } 
        $notes.Add((T 'apps.noteGeneric'))
        if (@($st.Dirs).Count -gt 0) {
            $notes.Add((T 'apps.matchedDirs') + ':')
            foreach ($d in @($st.Dirs)) { $notes.Add('  ' + [string]$d) }
        } else {
            $notes.Add((T 'apps.noMatchedDirs'))
        }
    } else {
        $notes.Add((T 'apps.noteProfile'))
    }
    if (@($st.Rules).Count -eq 0) { $notes.Add((T 'apps.noteNoClean')) }
    if (@($st.Migrate).Count -eq 0) { $notes.Add((T 'apps.noteNoMigrate')) }
    $notes.Add('')
    $notes.Add((T 'apps.noteJunction'))

    foreach ($r in @($st.Rules)) {
        $row = New-Object System.Windows.Forms.ListViewItem([string]$r.desc)
        $row.Tag = $r
        [void]$row.SubItems.Add('')
        [void]$row.SubItems.Add((T 'apps.stUnchecked'))
        [void]$script:AppCleanList.Items.Add($row)
        $script:AppRuleChecked[[string]$r.id] = $false
    }
    foreach ($m in @($st.Migrate)) {
        $exists = $false; $isLink = $false; $target = ''
        if ($m.Path -and (Test-Path -LiteralPath $m.Path)) {
            $exists = $true
            try {
                $gi = Get-Item -LiteralPath $m.Path -Force
                if ($gi.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    $isLink = $true
                    $target = [string](@($gi.Target) | Select-Object -First 1)
                }
            } catch { }
        }
        $row = New-Object System.Windows.Forms.ListViewItem([string]$m.Desc)
        $row.Tag = $m
        [void]$row.SubItems.Add([string]$m.Name)
        if (-not $exists) { [void]$row.SubItems.Add((T 'apps.migMissing')) }
        elseif ($isLink) { [void]$row.SubItems.Add((T 'apps.migLink')) }
        else { [void]$row.SubItems.Add((T 'apps.migLocal')) }
        [void]$script:AppMigList.Items.Add($row)
        $script:AppMigChecked[[string]$m.Path] = $false
    }
    $btnAppScan.Enabled = (@($st.Rules).Count -gt 0)
    $btnAppClean.Enabled = (@($st.Rules).Count -gt 0)
    $btnAppMigrate.Enabled = (@($st.Migrate).Count -gt 0)
    $txtAppNote.Text = ($notes -join "`r`n")
    Update-AppMigTargetLabel
}

function Start-AppScan {
    $App = $script:AppCurrent
    if (-not $App) { return }
    $st = Get-AppRulesFor -App $App
    $rules = @($st.Rules)
    if ($rules.Count -eq 0) { return }
    $script:AppRuleScanned = $true
    $i = 0
    foreach ($r in $rules) {
        $i++
        Set-Progress $i $rules.Count
        Set-Status ((T 'status.scanningRule') + ' ' + $i + '/' + $rules.Count + '  ' + [string]$r.desc)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $m = Measure-CleanRule -Rule $r
            $script:AppRuleSizes[[string]$r.id] = [double]$m.MB
            $script:AppRuleKnown[[string]$r.id] = [bool]$m.Known
        } catch {
            $script:AppRuleSizes[[string]$r.id] = 0.0
            $script:AppRuleKnown[[string]$r.id] = $false
        }
    }
    Reset-Progress
    # refresh size + state columns, auto-check items that exist (size > 0)
    foreach ($row in @($script:AppCleanList.Items)) {
        $r = $row.Tag
        $id = [string]$r.id
        if ($script:AppRuleKnown[$id] -eq $true -and [double]$script:AppRuleSizes[$id] -gt 0) {
            $row.SubItems[1].Text = Format-Size $script:AppRuleSizes[$id]
            $row.SubItems[2].Text = T 'apps.stReady'
            if ($script:AppRuleChecked[$id] -ne $true) {
                $script:AppRuleChecked[$id] = $true
                $row.Checked = $true
            }
        } else {
            $row.SubItems[1].Text = '0'
            $row.SubItems[2].Text = T 'apps.stEmpty'
        }
    }
    Set-Status ((T 'apps.scanDone') -f [string]$App.Name)
}

function Start-AppClean {
    $App = $script:AppCurrent
    if (-not $App) { return }
    $st = Get-AppRulesFor -App $App
    $sel = New-Object System.Collections.Generic.List[object]
    foreach ($r in @($st.Rules)) {
        if ($script:AppRuleChecked[[string]$r.id] -eq $true) { $sel.Add($r) }
    }
    if ($sel.Count -eq 0) { Show-Msg (T 'clean.noneSelected') 'info'; return }
    $msg = (T 'apps.confirmClean') -f [string]$App.Name, $sel.Count
    if (-not (Show-Ask $msg 'warn')) { return }
    $i = 0; $freed = 0.0; $locked = 0; $errors = 0
    $logLines = New-Object System.Collections.Generic.List[string]
    $logLines.Add('==== CleanC app clean ' + [string]$App.Name + ' ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ====')
    foreach ($r in $sel) {
        $i++
        Set-Progress $i $sel.Count
        Set-Status ((T 'status.cleaningRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$r.desc)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $res = Invoke-CleanRule -Rule $r -Apply $true
            $freed += [double]$res.FreedMB
            $locked += [int]$res.Locked
            $logLines.Add(('[{0}] {1}  freed={2} MB  locked={3}' -f [string]$r.id, [string]$r.desc, $res.FreedMB, $res.Locked))
        } catch {
            $errors++
            $logLines.Add(('[{0}] ERROR {1}' -f [string]$r.id, $_.Exception.Message))
        }
    }
    Reset-Progress
    try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
    Start-AppScan
    Update-HeaderInfo
    $done = (T 'apps.cleanDone') -f [string]$App.Name, (Format-Size $freed), $locked
    if ($errors -gt 0) { $done += '  ' + ((T 'clean.doneErrors') -f $errors) }
    Show-Msg $done 'info'
}

function Select-AppMigrateRoot {
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = T 'apps.pickDesc'
    $dlg.ShowNewFolderButton = $true
    if ($script:Settings.appMigrateRoot -and (Test-Path -LiteralPath $script:Settings.appMigrateRoot)) { $dlg.SelectedPath = $script:Settings.appMigrateRoot }
    if ($dlg.ShowDialog($form) -ne [System.Windows.Forms.DialogResult]::OK) { return $false }
    $p = [string]$dlg.SelectedPath
    if (-not $p) { return $false }
    if ($p.Length -le 3) { Show-Msg (T 'shader.targetRootRefused') 'warn'; return $false }
    $script:Settings.appMigrateRoot = $p
    Save-Settings
    Update-AppMigTargetLabel
    return $true
}

function Start-AppMigrate {
    $App = $script:AppCurrent
    if (-not $App) { return }
    $st = Get-AppRulesFor -App $App
    $sel = New-Object System.Collections.Generic.List[object]
    foreach ($m in @($st.Migrate)) {
        if ($script:AppMigChecked[[string]$m.Path] -eq $true) { $sel.Add($m) }
    }
    if ($sel.Count -eq 0) { Show-Msg (T 'apps.migNoneSelected') 'info'; return }
    if (-not $script:Settings.appMigrateRoot) {
        if (-not (Select-AppMigrateRoot)) { return }
    }
    $root = [string]$script:Settings.appMigrateRoot
    $msg = (T 'apps.confirmMigrate') -f [string]$App.Name, $sel.Count, $root
    if (-not (Show-Ask $msg 'warn')) { return }
    $i = 0; $moved = 0; $failed = 0
    $details = New-Object System.Collections.Generic.List[string]
    $logLines = New-Object System.Collections.Generic.List[string]
    $logLines.Add('==== CleanC app migrate ' + [string]$App.Name + ' -> ' + $root + ' ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ====')
    foreach ($m in $sel) {
        $i++
        Set-Progress $i $sel.Count
        Set-Status ((T 'status.migratingRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$m.Desc)
        [System.Windows.Forms.Application]::DoEvents()
        $target = Join-Path $root.TrimEnd('\') ([string]$m.Name)
        $r = Move-CleanDirectory -Source ([string]$m.Path) -Target $target -Apply -Label ([string]$m.Desc)
        if ($r.Status -eq 'moved') {
            $moved++
            $logLines.Add(('[{0}] moved {1} -> {2}' -f [string]$m.Name, [string]$m.Path, [string]$r.Message))
            $details.Add(('[OK] ' + [string]$m.Desc + ' -> ' + [string]$r.Target))
        } elseif ($r.Status -eq 'already') {
            $moved++
            $logLines.Add(('[{0}] already -> {1}' -f [string]$m.Name, [string]$r.Message))
            $details.Add(('[OK] ' + [string]$m.Desc + ' : ' + (T 'shader.rAlready')))
        } else {
            $failed++
            $logLines.Add(('[{0}] FAILED {1}' -f [string]$m.Name, [string]$r.Message))
            $details.Add(('[FAIL] ' + [string]$m.Desc + ' : ' + [string]$r.Message))
        }
    }
    Reset-Progress
    try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
    Update-AppDetail -App $App
    Update-HeaderInfo
    $summary = (T 'apps.migrateDone') -f $moved, $failed
    $show = $summary
    if ($details.Count -gt 0) {
        $keep = @($details | Select-Object -First 12)
        $show = $summary + "`r`n`r`n" + ($keep -join "`r`n")
    }
    if ($failed -gt 0) { Show-Msg $show 'warn' } else { Show-Msg $show 'info' }
}

$script:AppsView.Add_SelectedIndexChanged({
        try {
            if ($script:AppsView.SelectedItems.Count -eq 0) { return }
            Update-AppDetail -App $script:AppsView.SelectedItems[0].Tag
        } catch { Log-Start ('app select error: ' + $_.Exception.Message) }
    })

$script:AppCleanList.Add_ItemCheck({
        param($sender, $e)
        try {
            if ($null -eq $e.Item -or $null -eq $e.Item.Tag) { return }
            if ($script:AppRuleScanned) {
                $id = [string]$e.Item.Tag.id
                $script:AppRuleChecked[$id] = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
            } else {
                $script:AppRuleChecked[[string]$e.Item.Tag.id] = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
            }
        } catch { }
    })

$script:AppMigList.Add_ItemCheck({
        param($sender, $e)
        try {
            if ($null -eq $e.Item -or $null -eq $e.Item.Tag) { return }
            $script:AppMigChecked[[string]$e.Item.Tag.Path] = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
        } catch { }
    })

$txtAppSearch.Add_TextChanged({ Rebuild-AppsList })
$btnAppReload.Add_Click({ Load-AppsList })
$chkAppStore.Add_Click({
        $script:Settings.includeStore = [bool]$chkAppStore.Checked
        Save-Settings
        Load-AppsList
    })
$btnAppScan.Add_Click({ Start-AppScan })
$btnAppClean.Add_Click({ Start-AppClean })
$btnAppMigrate.Add_Click({ Start-AppMigrate })

function OnShowPage_apps {
    $chkAppStore.Checked = ($script:Settings.includeStore -eq $true)
    Update-AppMigTargetLabel
    if ($script:AppsList.Count -eq 0) { Load-AppsList }
    Update-HeaderInfo
}

$chkAppStore.Checked = ($script:Settings.includeStore -eq $true)
Update-AppMigTargetLabel
