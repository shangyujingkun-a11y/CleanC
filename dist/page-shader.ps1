# page-shader.ps1 -- dedicated shader cache page: clean or relocate GPU / game shader caches.
# Dot-sourced from app.ps1. ASCII only.

$script:ShaderChecked = @{}
$script:ShaderSizes = @{}
$script:ShaderKnown = @{}
$script:ShaderScanned = @{}
$script:ShaderStatus = @{}
$script:ShaderRendering = $false

$pnlShader = New-Object System.Windows.Forms.Panel
$pnlShader.Dock = 'Fill'
$pnlShader.Visible = $false
$contentHost.Controls.Add($pnlShader)
$script:PagePanels['shader'] = $pnlShader

$tbShader = New-Object System.Windows.Forms.Panel
$tbShader.Dock = 'Top'
$tbShader.Height = 46
$tbShader.Tag = 'card'
$pnlShader.Controls.Add($tbShader)

$lblShaderTitle = New-Object System.Windows.Forms.Label
$lblShaderTitle.Text = T 'shader.title'
$lblShaderTitle.Font = $script:FontBoldBig
$lblShaderTitle.Location = New-Object System.Drawing.Point(14, 10)
$lblShaderTitle.Size = New-Object System.Drawing.Size(300, 26)
$tbShader.Controls.Add($lblShaderTitle)

$pShaderBtns = New-Object System.Windows.Forms.Panel
$pShaderBtns.Dock = 'Right'
$pShaderBtns.Width = 650
$tbShader.Controls.Add($pShaderBtns)

$btnShScan = New-Object System.Windows.Forms.Button
$btnShScan.Text = T 'common.scan'
$btnShScan.Location = New-Object System.Drawing.Point(0, 8)
$btnShScan.Size = New-Object System.Drawing.Size(70, 28)
$pShaderBtns.Controls.Add($btnShScan)

$btnShAll = New-Object System.Windows.Forms.Button
$btnShAll.Text = T 'common.all'
$btnShAll.Location = New-Object System.Drawing.Point(76, 8)
$btnShAll.Size = New-Object System.Drawing.Size(60, 28)
$pShaderBtns.Controls.Add($btnShAll)

$btnShNone = New-Object System.Windows.Forms.Button
$btnShNone.Text = T 'common.none'
$btnShNone.Location = New-Object System.Drawing.Point(142, 8)
$btnShNone.Size = New-Object System.Drawing.Size(70, 28)
$pShaderBtns.Controls.Add($btnShNone)

$btnShClean = New-Object System.Windows.Forms.Button
$btnShClean.Text = T 'shader.cleanButton'
$btnShClean.Location = New-Object System.Drawing.Point(220, 8)
$btnShClean.Size = New-Object System.Drawing.Size(150, 28)
$pShaderBtns.Controls.Add($btnShClean)

$btnShMigrate = New-Object System.Windows.Forms.Button
$btnShMigrate.Text = T 'shader.migrateButton'
$btnShMigrate.Tag = 'accent'
$btnShMigrate.Location = New-Object System.Drawing.Point(378, 8)
$btnShMigrate.Size = New-Object System.Drawing.Size(170, 28)
$pShaderBtns.Controls.Add($btnShMigrate)

$pShaderTarget = New-Object System.Windows.Forms.Panel
$pShaderTarget.Dock = 'Top'
$pShaderTarget.Height = 36
$pShaderTarget.Tag = 'card'
$pnlShader.Controls.Add($pShaderTarget)

$lblShTarget = New-Object System.Windows.Forms.Label
$lblShTarget.Text = T 'shader.targetLabel'
$lblShTarget.Tag = 'muted'
$lblShTarget.Location = New-Object System.Drawing.Point(14, 9)
$lblShTarget.Size = New-Object System.Drawing.Size(268, 20)
$pShaderTarget.Controls.Add($lblShTarget)

$txtShTarget = New-Object System.Windows.Forms.TextBox
$txtShTarget.ReadOnly = $true
$txtShTarget.Location = New-Object System.Drawing.Point(286, 6)
$txtShTarget.Size = New-Object System.Drawing.Size(420, 24)
$txtShTarget.Anchor = 'Top,Left,Right'
$pShaderTarget.Controls.Add($txtShTarget)

$btnShPick = New-Object System.Windows.Forms.Button
$btnShPick.Text = T 'shader.pickButton'
$btnShPick.Location = New-Object System.Drawing.Point(716, 4)
$btnShPick.Size = New-Object System.Drawing.Size(110, 28)
$pShaderTarget.Controls.Add($btnShPick)
$pShaderTarget.Add_Resize({
        try {
            $w = $pShaderTarget.ClientSize.Width
            if ($w -lt 300) { return }
            $btnShPick.Left = $w - $btnShPick.Width - 14
            $txtShTarget.Width = [math]::Max(160, ($btnShPick.Left - 14) - $txtShTarget.Left)
        } catch { }
    })


$bodyShader = New-Object System.Windows.Forms.Panel
$bodyShader.Dock = 'Fill'
$pnlShader.Controls.Add($bodyShader)
$pnlShader.Controls.SetChildIndex($bodyShader, 0)
$pnlShader.Controls.SetChildIndex($pShaderTarget, 1)
$pnlShader.Controls.SetChildIndex($tbShader, 2)

$script:ShaderList = New-Object System.Windows.Forms.ListView
$script:ShaderList.Dock = 'Fill'
$script:ShaderList.View = 'Details'
$script:ShaderList.CheckBoxes = $true
$script:ShaderList.FullRowSelect = $true
$script:ShaderList.GridLines = $false
$script:ShaderList.HideSelection = $false
$script:ShaderList.BorderStyle = 'FixedSingle'
$null = $script:ShaderList.Columns.Add((T 'shader.colItem'), 330)
$null = $script:ShaderList.Columns.Add((T 'shader.colGroup'), 116)
$null = $script:ShaderList.Columns.Add((T 'shader.colSize'), 92, 'Right')
$null = $script:ShaderList.Columns.Add((T 'shader.colState'), 190)
$null = $script:ShaderList.Columns.Add((T 'shader.colNote'), 200)
Add-ListViewHeaderTheme -Lv $script:ShaderList
$bodyShader.Controls.Add($script:ShaderList)

$detailShader = New-Object System.Windows.Forms.Panel
$detailShader.Dock = 'Right'
$detailShader.Width = 300
$detailShader.Tag = 'card'
$bodyShader.Controls.Add($detailShader)

$lblShDT = New-Object System.Windows.Forms.Label
$lblShDT.Text = T 'clean.detailEmpty'
$lblShDT.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10.5, [System.Drawing.FontStyle]::Bold)
$lblShDT.Location = New-Object System.Drawing.Point(12, 10)
$lblShDT.Size = New-Object System.Drawing.Size(276, 46)
$detailShader.Controls.Add($lblShDT)

$lblShDM = New-Object System.Windows.Forms.Label
$lblShDM.Text = ''
$lblShDM.Tag = 'muted'
$lblShDM.Location = New-Object System.Drawing.Point(12, 58)
$lblShDM.Size = New-Object System.Drawing.Size(276, 18)
$detailShader.Controls.Add($lblShDM)

$lblShDB = New-Object System.Windows.Forms.Label
$lblShDB.Text = T 'shader.detailHint'
$lblShDB.Location = New-Object System.Drawing.Point(12, 82)
$lblShDB.Size = New-Object System.Drawing.Size(276, 128)
$detailShader.Controls.Add($lblShDB)

$lblShPC = New-Object System.Windows.Forms.Label
$lblShPC.Text = T 'clean.detailPaths'
$lblShPC.Tag = 'muted'
$lblShPC.Location = New-Object System.Drawing.Point(12, 216)
$lblShPC.Size = New-Object System.Drawing.Size(276, 18)
$detailShader.Controls.Add($lblShPC)

$txtShPaths = New-Object System.Windows.Forms.TextBox
$txtShPaths.Multiline = $true
$txtShPaths.ReadOnly = $true
$txtShPaths.ScrollBars = 'Vertical'
$txtShPaths.Location = New-Object System.Drawing.Point(12, 238)
$txtShPaths.Size = New-Object System.Drawing.Size(276, 300)
$txtShPaths.Anchor = 'Top,Bottom,Left,Right'
$txtShPaths.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 8)
$detailShader.Controls.Add($txtShPaths)

function Update-ShaderTargetBox {
    $tgt = [string]$script:Settings.shaderTarget
    if ($tgt) { $txtShTarget.Text = $tgt } else { $txtShTarget.Text = T 'shader.targetUnset' }
}

function Get-ShaderItemStatusText {
    param($Item)
    $id = [string]$Item.id
    if ($script:ShaderStatus.ContainsKey($id)) { return [string]$script:ShaderStatus[$id] }
    if ($Item.migratable -eq $true) { return (T 'shader.stLocal') }
    return (T 'shader.stCleanOnly')
}

function Update-ShaderDetail {
    param($Item)
    if (-not $Item) {
        $lblShDT.Text = T 'clean.detailEmpty'
        $lblShDM.Text = ''
        $lblShDB.Text = T 'shader.detailHint'
        $txtShPaths.Text = ''
        return
    }
    $lblShDT.Text = [string]$Item.desc
    $grp = T 'shader.groupGame'
    if ($Item.group -eq 'driver') { $grp = T 'shader.groupDriver' }
    $meta = $grp + '  |  ' + (T ('type.' + [string]$Item.type))
    if ($Item.migratable -eq $true) { $meta = $meta + '  |  ' + (T 'shader.metaMigratable') }
    $lblShDM.Text = $meta
    $body = [string]$Item.detail
    if (-not $body) { $body = [string]$Item.desc }
    $lblShDB.Text = $body
    $lines = New-Object System.Collections.Generic.List[string]
    $r = Get-CleanShaderRule -Item $Item
    foreach ($raw in @(Get-CleanRulePathList -Rule $r)) {
        $ex = [Environment]::ExpandEnvironmentVariables([string]$raw)
        $lines.Add('[PATH] ' + $ex)
        if ($Item.migratable -eq $true -and -not ($ex -match '[\*\?]')) {
            $st = Get-CleanLinkState -Path $ex
            if ($st.Exists -and $st.IsLink) { $lines.Add('  -> ' + [string]$st.Target) }
        } elseif ($ex -match '[\*\?]') {
            foreach ($d in @(Resolve-CleanTargets -Rule $r)) { $lines.Add('  ' + $d) }
        }
    }
    if ($Item.migratable -eq $true) {
        $lines.Add('')
        $lines.Add((T 'shader.junctionNote'))
    }
    $txtShPaths.Text = ($lines -join "`r`n")
}

function Rebuild-ShaderList {
    $script:ShaderRendering = $true
    $script:ShaderList.BeginUpdate()
    try {
        $script:ShaderList.Items.Clear()
        foreach ($grp in @('driver', 'game')) {
            $items = @($script:ShaderItems | Where-Object { $_.enabled -ne $false -and $_.group -eq $grp })
            if ($items.Count -eq 0) { continue }
            $gname = T 'shader.groupDriver'
            if ($grp -eq 'game') { $gname = T 'shader.groupGame' }
            $cat = New-Object System.Windows.Forms.ListViewItem(('  ' + $gname + '  (' + $items.Count + ')'))
            $cat.Tag = @{ kind = 'cat'; cat = $grp }
            $cat.Font = $script:FontBold
            [void]$cat.SubItems.Add('')
            $sum = 0.0; $any = $false; $chk = 0
            foreach ($it in $items) {
                $id = [string]$it.id
                if ($script:ShaderKnown[$id] -eq $true) { $sum += [double]$script:ShaderSizes[$id]; $any = $true }
                if ($script:ShaderChecked[$id] -eq $true) { $chk++ }
            }
            [void]$cat.SubItems.Add('')
            if ($any) { [void]$cat.SubItems.Add((Format-Size $sum)) } else { [void]$cat.SubItems.Add('') }
            [void]$cat.SubItems.Add('')
            [void]$cat.SubItems.Add('')
            [void]$script:ShaderList.Items.Add($cat)
            if ($chk -gt 0 -and $chk -eq $items.Count) { $cat.Checked = $true }
            foreach ($it in $items) {
                $id = [string]$it.id
                $row = New-Object System.Windows.Forms.ListViewItem([string]$it.desc)
                $row.Tag = @{ kind = 'item'; item = $it; grp = $grp }
                [void]$row.SubItems.Add($gname)
                if ($script:ShaderScanned[$id] -eq $true) {
                    if ($script:ShaderKnown[$id] -eq $true) { [void]$row.SubItems.Add((Format-Size $script:ShaderSizes[$id])) }
                    else { [void]$row.SubItems.Add('-') }
                } else { [void]$row.SubItems.Add('') }
                [void]$row.SubItems.Add((Get-ShaderItemStatusText -Item $it))
                [void]$row.SubItems.Add([string]$it.detail)
                [void]$script:ShaderList.Items.Add($row)
                if ($script:ShaderChecked[$id] -eq $true) { $row.Checked = $true }
            }
        }
    } catch {
        Log-Start ('shader rebuild error: ' + $_.Exception.Message)
    } finally {
        $script:ShaderList.EndUpdate()
        $script:ShaderRendering = $false
    }
}

function Start-ShaderScan {
    $items = @($script:ShaderItems | Where-Object { $_.enabled -ne $false })
    $i = 0
    Set-Status (T 'status.scanning')
    foreach ($it in $items) {
        $i++
        Set-Progress $i $items.Count
        Set-Status ((T 'status.scanningRule') + ' ' + $i + '/' + $items.Count + '  ' + [string]$it.desc)
        [System.Windows.Forms.Application]::DoEvents()
        $id = [string]$it.id
        try {
            if ($it.migratable -eq $true) {
                $p = [Environment]::ExpandEnvironmentVariables([string]$it.path)
                $st = Get-CleanLinkState -Path $p
                if (-not $st.Exists) {
                    $script:ShaderStatus[$id] = T 'shader.stMissing'
                    $script:ShaderSizes[$id] = 0.0
                    $script:ShaderKnown[$id] = $true
                } elseif ($st.IsLink) {
                    $script:ShaderStatus[$id] = ((T 'shader.stMoved') + ' -> ' + $st.Target)
                    $script:ShaderSizes[$id] = [double]$st.MB
                    $script:ShaderKnown[$id] = $true
                } else {
                    $script:ShaderStatus[$id] = T 'shader.stLocal'
                    $script:ShaderSizes[$id] = [double]$st.MB
                    $script:ShaderKnown[$id] = $true
                }
            } else {
                $r = Get-CleanShaderRule -Item $it
                $m = Measure-CleanRule -Rule $r
                $script:ShaderSizes[$id] = [double]$m.MB
                $script:ShaderKnown[$id] = [bool]$m.Known
                $script:ShaderStatus[$id] = T 'shader.stCleanOnly'
            }
        } catch {
            $script:ShaderSizes[$id] = 0.0
            $script:ShaderKnown[$id] = $false
        }
        $script:ShaderScanned[$id] = $true
    }
    Reset-Progress
    Rebuild-ShaderList
    Set-Status ((T 'shader.statusSummary') -f @($script:ShaderItems | Where-Object { $_.enabled -ne $false }).Count)
    [System.Windows.Forms.Application]::DoEvents()
}

function Get-ShaderSelectedItems {
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($it in $script:ShaderItems) {
        if ($it.enabled -eq $false) { continue }
        if ($script:ShaderChecked[[string]$it.id] -eq $true) { $out.Add($it) }
    }
    return $out
}

function Start-ShaderClean {
    $sel = @(Get-ShaderSelectedItems)
    if ($sel.Count -eq 0) { Show-Msg (T 'clean.noneSelected') 'info'; return }
    $msg = (T 'shader.confirmClean') -f $sel.Count
    if (-not (Show-Ask $msg 'warn')) { return }
    $i = 0; $freed = 0.0; $locked = 0; $errors = 0
    $logLines = New-Object System.Collections.Generic.List[string]
    $logLines.Add('==== CleanC shader clean ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ====')
    foreach ($it in $sel) {
        $i++
        Set-Progress $i $sel.Count
        Set-Status ((T 'status.cleaningRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$it.desc)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $r = Get-CleanShaderRule -Item $it
            $res = Invoke-CleanRule -Rule $r -Apply $true
            $freed += [double]$res.FreedMB
            $locked += [int]$res.Locked
            $logLines.Add(('[{0}] {1}  freed={2} MB  locked={3}' -f [string]$it.id, [string]$it.desc, $res.FreedMB, $res.Locked))
        } catch {
            $errors++
            $logLines.Add(('[{0}] ERROR {1}' -f [string]$it.id, $_.Exception.Message))
        }
        $script:ShaderScanned[[string]$it.id] = $false
    }
    Reset-Progress
    try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
    $script:ShaderScanned.Clear()
    Start-ShaderScan
    Update-HeaderInfo
    $done = (T 'shader.cleanDone') -f $sel.Count, (Format-Size $freed), $locked
    if ($errors -gt 0) { $done += '  ' + ((T 'clean.doneErrors') -f $errors) }
    Show-Msg $done 'info'
}

function Start-ShaderMigrate {
    $sel = New-Object System.Collections.Generic.List[object]
    foreach ($it in @(Get-ShaderSelectedItems)) {
        if ($it.migratable -eq $true) { $sel.Add($it) }
    }
    if ($sel.Count -eq 0) { Show-Msg (T 'shader.noneMigratable') 'info'; return }
    if (-not $script:Settings.shaderTarget) {
        if (-not (Select-ShaderTarget)) { return }
    }
    $root = [string]$script:Settings.shaderTarget
    $msg = (T 'shader.confirmMigrate') -f $sel.Count, $root
    if (-not (Show-Ask $msg 'warn')) { return }
    $i = 0; $moved = 0; $failed = 0
    $details = New-Object System.Collections.Generic.List[string]
    $logLines = New-Object System.Collections.Generic.List[string]
    $logLines.Add('==== CleanC shader migrate ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' -> ' + $root + ' ====')
    foreach ($it in $sel) {
        $i++
        Set-Progress $i $sel.Count
        Set-Status ((T 'status.migratingRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$it.desc)
        [System.Windows.Forms.Application]::DoEvents()
        $r = Move-CleanShaderItem -Item $it -TargetRoot $root -Apply
        if ($r.Status -eq 'moved') {
            $moved++
            $logLines.Add(('[{0}] moved -> {1}' -f [string]$it.id, [string]$r.Message))
            $details.Add(('[OK] ' + [string]$it.name + ' -> ' + [string]$r.Target))
        } elseif ($r.Status -eq 'already') {
            $moved++
            $logLines.Add(('[{0}] already -> {1}' -f [string]$it.id, [string]$r.Message))
            $details.Add(('[OK] ' + [string]$it.name + ' : ' + (T 'shader.rAlready')))
        } else {
            $failed++
            $logLines.Add(('[{0}] FAILED {1}' -f [string]$it.id, [string]$r.Message))
            $details.Add(('[FAIL] ' + [string]$it.name + ' : ' + [string]$r.Message))
        }
    }
    Reset-Progress
    try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
    Start-ShaderScan
    $summary = (T 'shader.migrateDone') -f $moved, $failed
    $show = $summary
    if ($details.Count -gt 0) {
        $keep = @($details | Select-Object -First 12)
        $show = $summary + "`r`n`r`n" + ($keep -join "`r`n")
    }
    if ($failed -gt 0) { Show-Msg $show 'warn' } else { Show-Msg $show 'info' }
}

function Select-ShaderTarget {
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = T 'shader.pickDesc'
    $dlg.ShowNewFolderButton = $true
    if ($script:Settings.shaderTarget -and (Test-Path -LiteralPath $script:Settings.shaderTarget)) { $dlg.SelectedPath = $script:Settings.shaderTarget }
    if ($dlg.ShowDialog($form) -ne [System.Windows.Forms.DialogResult]::OK) { return $false }
    $p = [string]$dlg.SelectedPath
    if (-not $p) { return $false }
    if ($p.Length -le 3) {
        Show-Msg (T 'shader.targetRootRefused') 'warn'
        return $false
    }
    $script:Settings.shaderTarget = $p
    Save-Settings
    Update-ShaderTargetBox
    return $true
}

$script:ShaderList.Add_SelectedIndexChanged({
        try {
            if ($script:ShaderList.SelectedItems.Count -eq 0) { return }
            $tg = $script:ShaderList.SelectedItems[0].Tag
            if ($tg -and $tg.kind -eq 'item') { Update-ShaderDetail -Item $tg.item }
            elseif ($tg -and $tg.kind -eq 'cat') {
                $lblShDT.Text = $(if ($tg.cat -eq 'driver') { T 'shader.groupDriver' } else { T 'shader.groupGame' })
                $lblShDM.Text = ''
                $lblShDB.Text = $(if ($tg.cat -eq 'driver') { T 'shader.groupDriverDesc' } else { T 'shader.groupGameDesc' })
                $txtShPaths.Text = ''
            }
        } catch { }
    })

$script:ShaderList.Add_ItemCheck({
        param($sender, $e)
        if ($script:ShaderRendering) { return }
        try {
            $it = $e.Item
            if ($null -eq $it -or $null -eq $it.Tag) { return }
            $newVal = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
            if ($it.Tag.kind -eq 'cat') {
                $script:ShaderRendering = $true
                try {
                    foreach ($row in @($script:ShaderList.Items)) {
                        if ($row.Tag -and $row.Tag.kind -eq 'item' -and $row.Tag.grp -eq $it.Tag.cat) {
                            $row.Checked = $newVal
                            $script:ShaderChecked[[string]$row.Tag.item.id] = $newVal
                        }
                    }
                } finally { $script:ShaderRendering = $false }
            } else {
                $script:ShaderChecked[[string]$it.Tag.item.id] = $newVal
            }
        } catch { Log-Start ('shader itemcheck error: ' + $_.Exception.Message) }
    })

$btnShScan.Add_Click({ Start-ShaderScan })
$btnShClean.Add_Click({ Start-ShaderClean })
$btnShMigrate.Add_Click({ Start-ShaderMigrate })
$btnShPick.Add_Click({ $null = Select-ShaderTarget })
$btnShAll.Add_Click({
        foreach ($it in $script:ShaderItems) { if ($it.enabled -ne $false) { $script:ShaderChecked[[string]$it.id] = $true } }
        Rebuild-ShaderList
    })
$btnShNone.Add_Click({
        foreach ($it in $script:ShaderItems) { $script:ShaderChecked[[string]$it.id] = $false }
        Rebuild-ShaderList
    })

function OnShowPage_shader {
    Update-ShaderTargetBox
    if ($script:ShaderList.Items.Count -eq 0) { Rebuild-ShaderList }
    Update-HeaderInfo
}

Update-ShaderTargetBox
Rebuild-ShaderList
