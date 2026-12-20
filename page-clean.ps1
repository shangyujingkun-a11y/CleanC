# page-clean.ps1 -- "Cleanup" page: universal rule catalog, grouped by category, Dism++ style.
# Dot-sourced from app.ps1 (shares its script scope). ASCII only; all text via T 'key'.

$script:FontBold = New-Object System.Drawing.Font('Microsoft YaHei UI', 9, [System.Drawing.FontStyle]::Bold)
$script:FontBoldBig = New-Object System.Drawing.Font('Microsoft YaHei UI', 11, [System.Drawing.FontStyle]::Bold)

$script:CleanChecked = @{}
$script:CleanSizes = @{}
$script:CleanKnown = @{}
$script:CleanScanned = @{}
$script:CleanNotes = @{}
$script:CleanRendering = $false
foreach ($r in $script:CleanRules) {
    $on = (($r.enabled -ne $false) -and ($r.defaultCheck -eq $true))
    $script:CleanChecked[[string]$r.id] = $on
}

$pnlClean = New-Object System.Windows.Forms.Panel
$pnlClean.Dock = 'Fill'
$pnlClean.Visible = $false
$contentHost.Controls.Add($pnlClean)
$script:PagePanels['clean'] = $pnlClean

# --- toolbar
$tbClean = New-Object System.Windows.Forms.Panel
$tbClean.Dock = 'Top'
$tbClean.Height = 46
$tbClean.Tag = 'card'
$pnlClean.Controls.Add($tbClean)

$lblCleanTitle = New-Object System.Windows.Forms.Label
$lblCleanTitle.Text = T 'clean.title'
$lblCleanTitle.Font = $script:FontBoldBig
$lblCleanTitle.Location = New-Object System.Drawing.Point(14, 10)
$lblCleanTitle.Size = New-Object System.Drawing.Size(320, 26)
$tbClean.Controls.Add($lblCleanTitle)

$pCleanBtns = New-Object System.Windows.Forms.Panel
$pCleanBtns.Dock = 'Right'
$pCleanBtns.Width = 600
$tbClean.Controls.Add($pCleanBtns)

$lblSearch = New-Object System.Windows.Forms.Label
$lblSearch.Text = T 'clean.search'
$lblSearch.Tag = 'muted'
$lblSearch.Location = New-Object System.Drawing.Point(0, 14)
$lblSearch.Size = New-Object System.Drawing.Size(44, 20)
$pCleanBtns.Controls.Add($lblSearch)

$txtSearch = New-Object System.Windows.Forms.TextBox
$txtSearch.Location = New-Object System.Drawing.Point(46, 10)
$txtSearch.Size = New-Object System.Drawing.Size(140, 24)
$pCleanBtns.Controls.Add($txtSearch)

$btnScan = New-Object System.Windows.Forms.Button
$btnScan.Text = T 'common.scan'
$btnScan.Location = New-Object System.Drawing.Point(194, 8)
$btnScan.Size = New-Object System.Drawing.Size(66, 28)
$pCleanBtns.Controls.Add($btnScan)

$btnAll = New-Object System.Windows.Forms.Button
$btnAll.Text = T 'common.all'
$btnAll.Location = New-Object System.Drawing.Point(264, 8)
$btnAll.Size = New-Object System.Drawing.Size(58, 28)
$pCleanBtns.Controls.Add($btnAll)

$btnNone = New-Object System.Windows.Forms.Button
$btnNone.Text = T 'common.none'
$btnNone.Location = New-Object System.Drawing.Point(326, 8)
$btnNone.Size = New-Object System.Drawing.Size(66, 28)
$pCleanBtns.Controls.Add($btnNone)

$btnSafe = New-Object System.Windows.Forms.Button
$btnSafe.Text = T 'clean.safeOnly'
$btnSafe.Location = New-Object System.Drawing.Point(396, 8)
$btnSafe.Size = New-Object System.Drawing.Size(86, 28)
$pCleanBtns.Controls.Add($btnSafe)

$btnClean = New-Object System.Windows.Forms.Button
$btnClean.Text = T 'clean.cleanButton'
$btnClean.Tag = 'accent'
$btnClean.Location = New-Object System.Drawing.Point(486, 8)
$btnClean.Size = New-Object System.Drawing.Size(108, 28)
$pCleanBtns.Controls.Add($btnClean)

# --- body
$bodyClean = New-Object System.Windows.Forms.Panel
$bodyClean.Dock = 'Fill'
$pnlClean.Controls.Add($bodyClean)
$pnlClean.Controls.SetChildIndex($bodyClean, 0)
$pnlClean.Controls.SetChildIndex($tbClean, 1)

$script:CleanList = New-Object System.Windows.Forms.ListView
$script:CleanList.Dock = 'Fill'
$script:CleanList.View = 'Details'
$script:CleanList.CheckBoxes = $true
$script:CleanList.FullRowSelect = $true
$script:CleanList.GridLines = $false
$script:CleanList.HideSelection = $false
$script:CleanList.BorderStyle = 'FixedSingle'
$null = $script:CleanList.Columns.Add((T 'clean.colItem'), 390)
$null = $script:CleanList.Columns.Add((T 'clean.colRisk'), 64)
$null = $script:CleanList.Columns.Add((T 'clean.colSize'), 92, 'Right')
$null = $script:CleanList.Columns.Add((T 'clean.colNote'), 240)
Add-ListViewHeaderTheme -Lv $script:CleanList
$bodyClean.Controls.Add($script:CleanList)

$detailClean = New-Object System.Windows.Forms.Panel
$detailClean.Dock = 'Right'
$detailClean.Width = 300
$detailClean.Tag = 'card'
$bodyClean.Controls.Add($detailClean)

$lblDetailTitle = New-Object System.Windows.Forms.Label
$lblDetailTitle.Text = T 'clean.detailEmpty'
$lblDetailTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10.5, [System.Drawing.FontStyle]::Bold)
$lblDetailTitle.Location = New-Object System.Drawing.Point(12, 10)
$lblDetailTitle.Size = New-Object System.Drawing.Size(276, 46)
$lblDetailTitle.Tag = ''
$detailClean.Controls.Add($lblDetailTitle)

$lblDetailMeta = New-Object System.Windows.Forms.Label
$lblDetailMeta.Text = ''
$lblDetailMeta.Tag = 'muted'
$lblDetailMeta.Location = New-Object System.Drawing.Point(12, 58)
$lblDetailMeta.Size = New-Object System.Drawing.Size(276, 18)
$detailClean.Controls.Add($lblDetailMeta)

$lblDetailBody = New-Object System.Windows.Forms.Label
$lblDetailBody.Text = T 'clean.detailHint'
$lblDetailBody.Tag = ''
$lblDetailBody.Location = New-Object System.Drawing.Point(12, 82)
$lblDetailBody.Size = New-Object System.Drawing.Size(276, 128)
$detailClean.Controls.Add($lblDetailBody)

$lblPathsCap = New-Object System.Windows.Forms.Label
$lblPathsCap.Text = T 'clean.detailPaths'
$lblPathsCap.Tag = 'muted'
$lblPathsCap.Location = New-Object System.Drawing.Point(12, 216)
$lblPathsCap.Size = New-Object System.Drawing.Size(276, 18)
$detailClean.Controls.Add($lblPathsCap)

$txtPaths = New-Object System.Windows.Forms.TextBox
$txtPaths.Multiline = $true
$txtPaths.ReadOnly = $true
$txtPaths.ScrollBars = 'Vertical'
$txtPaths.Location = New-Object System.Drawing.Point(12, 238)
$txtPaths.Size = New-Object System.Drawing.Size(276, 300)
$txtPaths.Anchor = 'Top,Bottom,Left,Right'
$txtPaths.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 8)
$detailClean.Controls.Add($txtPaths)

function Get-CleanVisibleRules {
    $q = $txtSearch.Text.Trim().ToLowerInvariant()
    $showDisabled = ($script:Settings.showDisabled -eq $true)
    $out = New-Object System.Collections.Generic.List[object]
    foreach ($r in $script:CleanRules) {
        if ($r.enabled -eq $false -and -not $showDisabled) { continue }
        if ($q) {
            $hay = ([string]$r.desc + ' ' + [string]$r.detail + ' ' + [string]$r.id + ' ' + [string]$r.category + ' ' + ((Get-CleanRulePathList -Rule $r) -join ' ')).ToLowerInvariant()
            if (-not $hay.Contains($q)) { continue }
        }
        $out.Add($r)
    }
    return $out
}

function Update-CleanTotals {
    $sum = 0.0; $sel = 0; $caution = 0
    foreach ($r in $script:CleanRules) {
        if ($r.enabled -eq $false) { continue }
        if ($script:CleanChecked[[string]$r.id] -ne $true) { continue }
        $sel++
        if ($r.risk -eq 'caution') { $caution++ }
        if ($script:CleanKnown[[string]$r.id] -eq $true) { $sum += [double]$script:CleanSizes[[string]$r.id] }
    }
    $msg = (T 'clean.statusSummary') -f $sel, (Format-Size $sum)
    if ($caution -gt 0) { $msg = $msg + '  ' + ((T 'clean.cautionSummary') -f $caution) }
    Set-Status $msg
}

function Rebuild-CleanList {
    $script:CleanRendering = $true
    $script:CleanList.BeginUpdate()
    try {
        $script:CleanList.Items.Clear()
        $visible = @(Get-CleanVisibleRules)
        foreach ($cat in $script:Categories) {
            $crules = @($visible | Where-Object { $_.category -eq $cat.id })
            if ($crules.Count -eq 0) { continue }
            $catItem = New-Object System.Windows.Forms.ListViewItem(('  ' + [string]$cat.name + '  (' + $crules.Count + ')'))
            $catItem.Tag = @{ kind = 'cat'; cat = [string]$cat.id }
            $catItem.Font = $script:FontBold
            [void]$catItem.SubItems.Add('')
            $catSum = 0.0; $catAny = $false; $catChecked = 0
            foreach ($r in $crules) {
                if ($script:CleanKnown[[string]$r.id] -eq $true) { $catSum += [double]$script:CleanSizes[[string]$r.id]; $catAny = $true }
                if ($script:CleanChecked[[string]$r.id] -eq $true -and $r.enabled -ne $false) { $catChecked++ }
            }
            [void]$catItem.SubItems.Add('')
            if ($catAny) { [void]$catItem.SubItems.Add((Format-Size $catSum)) } else { [void]$catItem.SubItems.Add('') }
            [void]$catItem.SubItems.Add([string]$cat.desc)
            [void]$script:CleanList.Items.Add($catItem)
            if ($catChecked -gt 0 -and $catChecked -eq $crules.Count) { $catItem.Checked = $true } elseif ($catChecked -gt 0) { $catItem.Checked = $false }
            foreach ($r in $crules) {
                $item = New-Object System.Windows.Forms.ListViewItem([string]$r.desc)
                $item.Tag = @{ kind = 'rule'; rule = $r; cat = [string]$r.category }
                [void]$item.SubItems.Add((T ('risk.' + [string]$r.risk)))
                $id = [string]$r.id
                if ($script:CleanScanned[$id] -eq $true) {
                    if ($script:CleanKnown[$id] -eq $true) { [void]$item.SubItems.Add((Format-Size $script:CleanSizes[$id])) }
                    else { [void]$item.SubItems.Add('-') }
                } else { [void]$item.SubItems.Add('') }
                $note = ''
                if ($script:CleanNotes.ContainsKey($id)) { $note = [string]$script:CleanNotes[$id] }
                if ($r.enabled -eq $false) { $note = (T 'clean.disabledMark') + ' ' + $note }
                [void]$item.SubItems.Add($note)
                [void]$script:CleanList.Items.Add($item)
                if ($script:CleanChecked[$id] -eq $true -and $r.enabled -ne $false) { $item.Checked = $true }
                if ($r.enabled -eq $false) { $item.ForeColor = (CColor $script:Pal.muted) }
            }
        }
    } catch {
        Log-Start ('clean rebuild error: ' + $_.Exception.Message)
    } finally {
        $script:CleanList.EndUpdate()
        $script:CleanRendering = $false
    }
    Update-CleanTotals
}

function Update-CleanDetail {
    param($Rule)
    if (-not $Rule) {
        $lblDetailTitle.Text = T 'clean.detailEmpty'
        $lblDetailMeta.Text = ''
        $lblDetailBody.Text = T 'clean.detailHint'
        $txtPaths.Text = ''
        return
    }
    $lblDetailTitle.Text = [string]$Rule.desc
    $meta = (T ('risk.' + [string]$Rule.risk)) + '  |  ' + (T ('type.' + [string]$Rule.type))
    if ($Rule.enabled -eq $false) { $meta = $meta + '  |  ' + (T 'clean.disabledMark') }
    $lblDetailMeta.Text = $meta
    $body = [string]$Rule.detail
    if (-not $body) { $body = T 'clean.detailFallback' }
    $lblDetailBody.Text = $body
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($t in @(Get-CleanRuleTargetInfo -Rule $Rule)) {
        if ($t.Ok) { $lines.Add('[OK] ' + [string]$t.Path) }
        else { $lines.Add('[--] ' + [string]$t.Path + '  (' + [string]$t.Reason + ')') }
    }
    foreach ($raw in @(Get-CleanRulePathList -Rule $Rule)) {
        if ($raw -and $raw -match '[\*\?]') { $lines.Add('[*]  ' + [Environment]::ExpandEnvironmentVariables([string]$raw)) }
    }
    if ($lines.Count -eq 0) { $lines.Add((T 'clean.noTargets')) }
    if ($lines.Count -gt 40) {
        $extra = (T 'clean.morePaths') -f ($lines.Count - 40)
        $keep = @($lines | Select-Object -First 40)
        $keep += $extra
        $lines = @($keep)
    }
    $txtPaths.Text = ($lines -join "`r`n")
}

function Start-CleanScan {
    $rules = @(Get-CleanVisibleRules | Where-Object { $_.enabled -ne $false })
    if ($rules.Count -eq 0) { Set-Status (T 'clean.noneVisible'); return }
    $i = 0
    Set-Status (T 'status.scanning')
    foreach ($r in $rules) {
        $i++
        Set-Progress $i $rules.Count
        Set-Status ((T 'status.scanningRule') + ' ' + $i + '/' + $rules.Count + '  ' + [string]$r.desc)
        [System.Windows.Forms.Application]::DoEvents()
        $id = [string]$r.id
        try {
            $m = Measure-CleanRule -Rule $r
            $script:CleanSizes[$id] = [double]$m.MB
            $script:CleanKnown[$id] = [bool]$m.Known
            $script:CleanNotes[$id] = ''
        } catch {
            $script:CleanSizes[$id] = 0
            $script:CleanKnown[$id] = $false
            $script:CleanNotes[$id] = $_.Exception.Message
        }
        $script:CleanScanned[$id] = $true
    }
    Reset-Progress
    Rebuild-CleanList
    [System.Windows.Forms.Application]::DoEvents()
}

function Start-CleanRun {
    $sel = New-Object System.Collections.Generic.List[object]
    foreach ($r in @(Get-CleanVisibleRules)) {
        if ($r.enabled -eq $false) { continue }
        if ($script:CleanChecked[[string]$r.id] -eq $true) { $sel.Add($r) }
    }
    if ($sel.Count -eq 0) { Show-Msg (T 'clean.noneSelected') 'info'; return }
    $caution = @($sel | Where-Object { $_.risk -eq 'caution' }).Count
    $est = 0.0
    foreach ($r in $sel) { if ($script:CleanKnown[[string]$r.id] -eq $true) { $est += [double]$script:CleanSizes[[string]$r.id] } }
    $msg = (T 'clean.confirmClean') -f $sel.Count, (Format-Size $est)
    if ($caution -gt 0) { $msg = $msg + "`r`n`r`n" + ((T 'clean.confirmCaution') -f $caution) }
    if (-not (Show-Ask $msg 'warn')) { return }
    $i = 0; $totalFreed = 0.0; $totalLocked = 0; $errors = 0
    $logLines = New-Object System.Collections.Generic.List[string]
    $stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    $logLines.Add('==== CleanC clean ' + $stamp + ' ====')
    foreach ($r in $sel) {
        $i++
        Set-Progress $i $sel.Count
        Set-Status ((T 'status.cleaningRule') + ' ' + $i + '/' + $sel.Count + '  ' + [string]$r.desc)
        [System.Windows.Forms.Application]::DoEvents()
        try {
            $res = Invoke-CleanRule -Rule $r -Apply $true
            $totalFreed += [double]$res.FreedMB
            $totalLocked += [int]$res.Locked
            $logLines.Add(('[{0}] {1}  freed={2} MB  locked={3}  note={4}' -f [string]$r.id, [string]$r.desc, $res.FreedMB, $res.Locked, [string]$res.Note))
            $script:CleanSizes[[string]$r.id] = 0.0
            $script:CleanKnown[[string]$r.id] = $false
        } catch {
            $errors++
            $logLines.Add(('[{0}] ERROR {1}' -f [string]$r.id, $_.Exception.Message))
        }
    }
    Reset-Progress
    $logLines.Add(('---- total freed {0} MB, locked {1}, errors {2}' -f [math]::Round($totalFreed, 1), $totalLocked, $errors))
    try { Add-Content -LiteralPath $logPath -Value ($logLines -join "`r`n") -Encoding UTF8 } catch { }
    try {
        if (-not (Test-Path -LiteralPath $reportDir)) { $null = New-Item -ItemType Directory -Path $reportDir -Force }
        $rf = Join-Path $reportDir ('clean-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.txt')
        Set-Content -LiteralPath $rf -Value ($logLines -join "`r`n") -Encoding UTF8
    } catch { }
    Rebuild-CleanList
    Update-HeaderInfo
    $done = (T 'clean.done') -f $sel.Count, (Format-Size $totalFreed), $totalLocked
    if ($errors -gt 0) { $done += '  ' + ((T 'clean.doneErrors') -f $errors) }
    Set-Status $done
    Show-Msg $done 'info'
}

$script:CleanList.Add_SelectedIndexChanged({
        try {
            if ($script:CleanList.SelectedItems.Count -eq 0) { return }
            $tg = $script:CleanList.SelectedItems[0].Tag
            if ($tg -and $tg.kind -eq 'rule') { Update-CleanDetail -Rule $tg.rule }
            elseif ($tg -and $tg.kind -eq 'cat') {
                $c = @($script:Categories | Where-Object { $_.id -eq $tg.cat })
                $lblDetailTitle.Text = $(if ($c.Count -gt 0) { [string]$c[0].name } else { [string]$tg.cat })
                $lblDetailMeta.Text = T 'clean.categoryMeta'
                $lblDetailBody.Text = $(if ($c.Count -gt 0) { [string]$c[0].desc } else { '' })
                $txtPaths.Text = ''
            }
        } catch { }
    })

$script:CleanList.Add_ItemCheck({
        param($sender, $e)
        if ($script:CleanRendering) { return }
        try {
            $it = $e.Item
            if ($null -eq $it -or $null -eq $it.Tag) { return }
            $newVal = ($e.NewValue -eq [System.Windows.Forms.CheckState]::Checked)
            if ($it.Tag.kind -eq 'cat') {
                $script:CleanRendering = $true
                try {
                    foreach ($row in @($script:CleanList.Items)) {
                        if ($row.Tag -and $row.Tag.kind -eq 'rule' -and $row.Tag.cat -eq $it.Tag.cat) {
                            $row.Checked = $newVal
                            $script:CleanChecked[[string]$row.Tag.rule.id] = $newVal
                        }
                    }
                } finally { $script:CleanRendering = $false }
            } else {
                $script:CleanChecked[[string]$it.Tag.rule.id] = $newVal
            }
            Update-CleanTotals
        } catch { Log-Start ('itemcheck error: ' + $_.Exception.Message) }
    })

$txtSearch.Add_TextChanged({ Rebuild-CleanList })
$btnScan.Add_Click({ Start-CleanScan })
$btnClean.Add_Click({ Start-CleanRun })
$btnAll.Add_Click({
        foreach ($r in @(Get-CleanVisibleRules)) { if ($r.enabled -ne $false) { $script:CleanChecked[[string]$r.id] = $true } }
        Rebuild-CleanList
    })
$btnNone.Add_Click({
        foreach ($r in @(Get-CleanVisibleRules)) { $script:CleanChecked[[string]$r.id] = $false }
        Rebuild-CleanList
    })
$btnSafe.Add_Click({
        foreach ($r in @(Get-CleanVisibleRules)) {
            if ($r.enabled -eq $false) { continue }
            $script:CleanChecked[[string]$r.id] = ($r.risk -eq 'safe' -and $r.defaultCheck -eq $true)
        }
        Rebuild-CleanList
    })

function OnShowPage_clean {
    if ($script:CleanList.Items.Count -eq 0) { Rebuild-CleanList }
    Update-CleanTotals
    Update-HeaderInfo
}

Rebuild-CleanList
