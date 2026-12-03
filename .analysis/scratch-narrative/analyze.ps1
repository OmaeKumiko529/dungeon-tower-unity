$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '..\..\Assets\Scripts\StoryEngine'
$dir = (Resolve-Path $dir).Path
$files = Get-ChildItem $dir -Filter *.json | Where-Object { $_.Name -ne 'flagLibrary.json' -and $_.Name -ne 'sampleIndex.json' -and $_.Name -notlike 'corpus_*' }
$stories = @{}
foreach ($f in $files) {
    $j = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $j.storyID) { continue }
    $stories[$j.storyID] = [pscustomobject]@{ File = $f.Name; Nodes = $j.nodes; ByID = @{} }
    foreach ($n in $j.nodes) { $stories[$j.storyID].ByID[[int]$n.nodeID] = $n }
}
$flags = (Get-Content (Join-Path $dir 'flagLibrary.json') -Raw -Encoding UTF8 | ConvertFrom-Json).flags.flagID
$allSet = @{}; $allClear = @{}
$rows = @()
foreach ($sid in $stories.Keys) {
    $s = $stories[$sid]; $nodes = $s.Nodes
    $withOptions = @($nodes | Where-Object { $_.options -and $_.options.Count -gt 0 })
    $optCounts = @($withOptions | ForEach-Object { $_.options.Count })
    $withCheck = @($nodes | Where-Object { $_.check -and $_.check.against })
    $withRoll = @($nodes | Where-Object { $_.roll -and [int]$_.roll.q -gt 0 })
    $withDraw = @($nodes | Where-Object { $_.drawCard })
    $withAdj = @($nodes | Where-Object { ($_.adjust -and $_.adjust.Count -gt 0) -or ($_.addItem -and $_.addItem.Count -gt 0) -or ($_.money -ne 0) -or ($_.npcAdjust -and $_.npcAdjust.Count -gt 0) })
    $withLinks = @($nodes | Where-Object { $_.links -and $_.links.Count -gt 0 })
    $ends = @($nodes | Where-Object { $_.isEnd })
    $tr = @($nodes | Where-Object { $_.textRules -and $_.textRules.Count -gt 0 })
    $texts = @($nodes | ForEach-Object { $t = $_.text; if ($t -and $t.Trim()) { $t } })
    $lens = @($texts | ForEach-Object { $_.Length } | Sort-Object)
    $avg = if ($lens.Count) { [math]::Round(($lens | Measure-Object -Sum).Sum / $lens.Count) } else { 0 }
    $uniq = @($texts | Sort-Object -Unique).Count - $texts.Count
    foreach ($n in $nodes) {
        if ($n.setFlags) { foreach ($fl in $n.setFlags) { if ($fl) { $allSet[$fl] = $true } } }
        if ($n.clearFlags) { foreach ($fl in $n.clearFlags) { if ($fl) { $allClear[$fl] = $true } } }
    }
    $rows += [pscustomobject]@{
        Story = $sid; File = $s.File; Nodes = $nodes.Count
        OptionsNodes = $withOptions.Count; OptionTotal = ($optCounts | Measure-Object -Sum).Sum
        MaxOpts = if ($optCounts.Count) { ($optCounts | Measure-Object -Maximum).Maximum } else { 0 }
        Check = $withCheck.Count; Roll = $withRoll.Count; Draw = $withDraw.Count
        Links = $withLinks.Count; IsEnd = $ends.Count; TextRules = $tr.Count; Adj = $withAdj.Count
        MinLen = if ($lens.Count) { $lens[0] } else { 0 }
        AvgLen = $avg
        MaxLen = if ($lens.Count) { $lens[-1] } else { 0 }
        EmptyText = @($nodes | Where-Object { -not $_.text -or -not $_.text.Trim() }).Count
        DupTextNodes = $uniq
    }
}
$rows | Sort-Object Story | Format-Table -AutoSize | Out-String -Width 250

Write-Host "=== jump target validation ==="
$refPattern = '^#?\d+$'
function Test-Ref($sid, $ref) {
    if (-not $ref) { return $true }
    $t = "$ref".Trim()
    if ($t -match '^(?<s>[^:]+):(?<n>#?\d+)$') { $ts = $Matches.s.Trim(); $tn = [int]($Matches.n.TrimStart('#')); return ($stories.ContainsKey($ts) -and $stories[$ts].ByID.ContainsKey($tn)) }
    if ($t -match '^#?\d+$') { $tn = [int]$t.TrimStart('#'); return $stories[$sid].ByID.ContainsKey($tn) }
    return $stories.ContainsKey($t)
}
$bad = @()
foreach ($sid in $stories.Keys) {
    foreach ($n in $stories[$sid].Nodes) {
        $refs = @()
        if ($n.nextNodeID) { $refs += @('nextNodeID', $n.nextNodeID) }
        if ($n.nextStoryID) { $refs += @('nextStoryID', $n.nextStoryID) }
        if ($n.jumpNodeID) { $refs += @('jumpNodeID', $n.jumpNodeID) }
        if ($n.jumpStoryID) { $refs += @('jumpStoryID', $n.jumpStoryID) }
        if ($n.check -and $n.check.against) {
            foreach ($k in 'critSuccess', 'success', 'hard', 'fail', 'critFail') { $v = $n.check.$k; if ($v) { $refs += @("check.$k", $v) } else { $bad += "$sid node $($n.nodeID): check.$k EMPTY" } }
        }
        if ($n.links) { $i = 0; foreach ($l in $n.links) { $i++; $t = if ($l.jumpNodeID) { $l.jumpNodeID } elseif ($l.jumpStoryID) { $l.jumpStoryID } else { '' }; if ($t) { $refs += @("links[$i]", $t) } else { $bad += "$sid node $($n.nodeID): links[$i] no target" } } }
        if ($n.options) { $i = 0; foreach ($o in $n.options) { $i++; $t = if ($o.jumpNodeID) { $o.jumpNodeID } elseif ($o.jumpStoryID) { $o.jumpStoryID } else { '' }; if ($t) { $refs += @("option[$i]", $t) } else { $bad += "$sid node $($n.nodeID): option[$i] no target" } } }
        for ($i = 0; $i -lt $refs.Count; $i += 2) {
            if (-not (Test-Ref $sid $refs[$i + 1])) { $bad += "$sid node $($n.nodeID): $($refs[$i]) -> $($refs[$i+1]) NOT FOUND" }
        }
        # nodes with no exit at all
        $hasExit = ($n.isEnd -eq $true) -or ($n.nextNodeID) -or ($n.nextStoryID) -or ($n.jumpNodeID) -or ($n.jumpStoryID) -or ($n.options -and $n.options.Count -gt 0) -or ($n.links -and $n.links.Count -gt 0) -or ($n.check -and $n.check.against) -or ($n.drawCard)
        if (-not $hasExit) { $bad += "$sid node $($n.nodeID): NO EXIT (falls through array order)" }
        if ($n.check -and $n.check.against -and -not $n.roll) { $bad += "$sid node $($n.nodeID): CHECK WITHOUT ROLL" }
    }
}
$bad | ForEach-Object { $_ }
Write-Host "`n=== flags: declared / set / cleared ==="
foreach ($fl in $flags) { "{0,-24} set={1,-5} clear={2}" -f $fl, $allSet.ContainsKey($fl), $allClear.ContainsKey($fl) }
Write-Host "`n=== flags referenced in text/links but not declared ==="
Write-Host "`n=== hotel narrative dump ==="
foreach ($n in ($stories['hotel'].Nodes | Sort-Object { [int]$_.nodeID })) {
    Write-Host ("--- hotel:{0} [{1}] mask={2} end={3} next={4}/{5} jump={6}/{7}" -f $n.nodeID, $n.characterName, $n.isMask, $n.isEnd, $n.nextNodeID, $n.nextStoryID, $n.jumpNodeID, $n.jumpStoryID)
    if ($n.text) { Write-Host ($n.text -replace "`n", ' / ') }
    if ($n.textRules) { $i = 0; foreach ($r in $n.textRules) { $i++; Write-Host ("  [textRule{0} cond={1}] {2}" -f $i, (($r.conditions | ForEach-Object { "$($_.stat)$($_.op)$($_.value)" }) -join ','), ($r.text -replace "`n", ' / ')) } }
    if ($n.options) { $i = 0; foreach ($o in $n.options) { $i++; Write-Host ("  opt{0}: {1} -> {2}{3}" -f $i, $o.optionText, $o.jumpNodeID, $o.jumpStoryID) } }
    if ($n.links) { $i = 0; foreach ($l in $n.links) { $i++; Write-Host ("  link{0}: {1} {2} {3} -> {4}{5}" -f $i, $l.condition.left, $l.condition.op, $l.condition.right, $l.jumpNodeID, $l.jumpStoryID) } }
    if ($n.check -and $n.check.against) { Write-Host ("  check vs {0}: CS={1} S={2} H={3} F={4} CF={5}" -f $n.check.against, $n.check.critSuccess, $n.check.success, $n.check.hard, $n.check.fail, $n.check.critFail) }
    if ($n.adjust) { Write-Host ("  adjust: " + (($n.adjust | ForEach-Object { if ($_.equipID) { "equip:$($_.equipID)" } else { "$($_.stat)$($_.value)" } }) -join ', ')) }
    if ($n.money) { Write-Host "  money: $($n.money)" }
    if ($n.addItem) { Write-Host ("  addItem: " + (($n.addItem | ForEach-Object { "$($_.id)x$($_.count)" }) -join ', ')) }
}
