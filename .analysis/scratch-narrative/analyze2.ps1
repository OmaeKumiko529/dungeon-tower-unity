$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Assets\Scripts\StoryEngine')).Path
$names = 'intro1.json','intro2.json','town.json','hotel.json','room.json','sampleStory.json'
$stories = @{}
foreach ($fn in $names) {
    $j = Get-Content (Join-Path $dir $fn) -Raw -Encoding UTF8 | ConvertFrom-Json
    $stories[$j.storyID] = [pscustomobject]@{ File = $fn; Nodes = $j.nodes; ByID = @{} }
    foreach ($n in $j.nodes) { $stories[$j.storyID].ByID[[int]$n.nodeID] = $n }
}
Write-Host "=== stats (full) ==="
foreach ($sid in $stories.Keys) {
    $s = $stories[$sid]; $nodes = $s.Nodes
    $texts = @($nodes | Where-Object { $_.text -and $_.text.Trim() } | ForEach-Object { $_.text })
    $lens = @($texts | ForEach-Object { $_.Length })
    $lenSum = ($lens | Measure-Object -Sum).Sum
    $optNodes = @($nodes | Where-Object { $_.options -and $_.options.Count -gt 0 })
    $singleOpt = @($optNodes | Where-Object { $_.options.Count -eq 1 })
    $isEndOpt = @($nodes | Where-Object { $_.isEnd -and $_.options -and $_.options.Count -gt 0 })
    $checkOpt = @($nodes | Where-Object { $_.check -and $_.check.against -and $_.options -and $_.options.Count -gt 0 })
    $isEndNext = @($nodes | Where-Object { $_.isEnd -and ($_.nextNodeID -or $_.nextStoryID) })
    $noMaskField = @($nodes | Where-Object { -not ($_.PSObject.Properties.Name -contains 'isMask') })
    $emptyText = @($nodes | Where-Object { -not $_.text -or -not $_.text.Trim() })
    $dupWithin = @($texts | Group-Object | Where-Object { $_.Count -gt 1 })
    "--- $sid ($($s.File)) nodes=$($nodes.Count) avgLen=$(if($lens.Count){[math]::Round($lenSum/$lens.Count)}) maxLen=$(if($lens.Count){($lens|Measure-Object -Maximum).Maximum}) emptyText=$($emptyText.Count) optionNodes=$($optNodes.Count) singleOptionNodes=$($singleOpt.Count) isEnd+options=$($isEndOpt.Count) check+options=$($checkOpt.Count) isEnd+next=$($isEndNext.Count) noIsMaskField=$($noMaskField.Count) dupTextGroups=$($dupWithin.Count)"
}
Write-Host "`n=== array order (nodeID sequence) ==="
foreach ($sid in $stories.Keys) { $seq = @($stories[$sid].Nodes | ForEach-Object { [int]$_.nodeID }); "$sid : $($seq -join ',')" }
Write-Host "`n=== fallthrough (nodes with no exit -> array-next nodeID) ==="
foreach ($sid in $stories.Keys) {
    $nodes = $stories[$sid].Nodes
    for ($i = 0; $i -lt $nodes.Count; $i++) {
        $n = $nodes[$i]
        $hasExit = ($n.isEnd -eq $true) -or $n.nextNodeID -or $n.nextStoryID -or $n.jumpNodeID -or $n.jumpStoryID -or ($n.options -and $n.options.Count -gt 0) -or ($n.links -and $n.links.Count -gt 0) -or ($n.check -and $n.check.against) -or $n.drawCard
        if (-not $hasExit) {
            $nextID = if ($i + 1 -lt $nodes.Count) { $nodes[$i + 1].nodeID } else { 'END-OF-FILE' }
            "$sid node $($n.nodeID) [idx $i] -> fallthrough nodeID=$nextID"
        }
    }
}
Write-Host "`n=== single-option nodes (fake choice candidate) ==="
foreach ($sid in $stories.Keys) {
    foreach ($n in $stories[$sid].Nodes) {
        if ($n.options -and $n.options.Count -eq 1) {
            $o = $n.options[0]
            "$sid node $($n.nodeID) option='$($o.optionText)' -> $($o.jumpNodeID)$($o.jumpStoryID)  prevText='$(if($n.text){$n.text.Substring(0,[Math]::Min(40,$n.text.Length))})'"
        }
    }
}
Write-Host "`n=== options targets shared / same-target (all options -> same node) ==="
foreach ($sid in $stories.Keys) {
    foreach ($n in $stories[$sid].Nodes) {
        if ($n.options -and $n.options.Count -gt 1) {
            $targets = @($n.options | ForEach-Object { if ($_.jumpNodeID) { $_.jumpNodeID } else { $_.jumpStoryID } })
            $uniqT = @($targets | Sort-Object -Unique)
            if ($uniqT.Count -eq 1) { "$sid node $($n.nodeID): ALL options -> $($uniqT[0]) ($($n.options.Count) options)" }
            else { "$sid node $($n.nodeID): $($n.options.Count) opts -> [$($targets -join ' | ')]  texts=[$(@($n.options | ForEach-Object { $_.optionText }) -join ' | ')]" }
        }
    }
}
Write-Host "`n=== nodes with empty text (except pure router) ==="
foreach ($sid in $stories.Keys) {
    foreach ($n in $stories[$sid].Nodes) {
        if ((-not $n.text -or -not $n.text.Trim()) -and -not ($n.jumpNodeID -or $n.jumpStoryID)) {
            "$sid node $($n.nodeID) char='$($n.characterName)' end=$($n.isEnd) next=$($n.nextNodeID) opts=$(@($n.options).Count) links=$(@($n.links).Count)"
        }
    }
}
Write-Host "`n=== mask field missing count per file & mask value pattern (first 20) ==="
foreach ($sid in $stories.Keys) {
    $vals = @($stories[$sid].Nodes | ForEach-Object { if ($_.isMask -eq $true) { 'T' } else { 'F' } })
    "$sid : $($vals -join '')"
}
Write-Host "`n=== all placeholder tokens used ==="
$tokens = @{}
foreach ($sid in $stories.Keys) { foreach ($n in $stories[$sid].Nodes) {
    $t = $n.text; if (-not $t) { continue }
    foreach ($m in [regex]::Matches($t, '\{[^{}\[\]"]*\}')) { $k = $m.Value; if (-not $tokens.ContainsKey($k)) { $tokens[$k] = @() }; if ($tokens[$k] -notcontains $sid) { $tokens[$k] += $sid } }
} }
$tokens.Keys | Sort-Object | ForEach-Object { "$_  [$($tokens[$_] -join ',')]" }
Write-Host "`n=== textRules nodes detail ==="
foreach ($sid in $stories.Keys) { foreach ($n in $stories[$sid].Nodes) {
    if ($n.textRules -and $n.textRules.Count -gt 0) {
        "$sid node $($n.nodeID): $($n.textRules.Count) rules, conds: $(@($n.textRules | ForEach-Object { '[' + (@($_.conditions | ForEach-Object { "$($_.stat)$($_.op)$($_.value)" }) -join ',') + ']' }) -join ' ')"
    }
} }
Write-Host "`n=== duplicated long sentences across all files ==="
$lines = @{}
foreach ($sid in $stories.Keys) { foreach ($n in $stories[$sid].Nodes) {
    $t = $n.text; if (-not $t) { continue }
    foreach ($piece in ($t -split '[。！？\n]')) {
        $p = $piece.Trim()
        if ($p.Length -ge 12) { $key = "${sid}:$($n.nodeID)"; if (-not $lines.ContainsKey($p)) { $lines[$p] = @() }; if ($lines[$p] -notcontains $key) { $lines[$p] += $key } }
    }
} }
$lines.GetEnumerator() | Where-Object { $_.Value.Count -gt 1 } | Sort-Object { $_.Value.Count } -Descending | ForEach-Object { "$($_.Value.Count)x: $($_.Key)  @ $($_.Value -join ', ')" }
