$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Assets\Scripts\StoryEngine')).Path
$index = Get-Content (Join-Path $dir 'sampleIndex.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Host "sampleIndex: $($index | ConvertTo-Json -Compress)"

$files = Get-ChildItem $dir -Filter '*.json' | Where-Object { $_.Name -notin @('sampleIndex.json','flagLibrary.json') -and $_.Name -notlike 'corpus_*' }
$fileTable = @{}
foreach ($f in ($files | Sort-Object Name)) {
    $j = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $sid = [string]$j.storyID
    if ($fileTable.ContainsKey($sid)) { Write-Host "  [duplicate storyID] $sid in $($f.Name) (ignored, first=$($fileTable[$sid].File))"; continue }
    $byID = @{}; $order = @()
    foreach ($n in $j.nodes) { $byID[[int]$n.nodeID] = $n; $order += [int]$n.nodeID }
    $fileTable[$sid] = [pscustomobject]@{ File=$f.Name; Nodes=$j.nodes; ByID=$byID; Order=$order }
}
function EntryNode([string]$sid) {
    $t = $fileTable[$sid]
    if ($t.ByID.ContainsKey(0)) { return 0 }
    return $t.Order[0]
}
function AddEdge([System.Collections.ArrayList]$list, [string]$kind, [string]$target, [int]$node) {
    [void]$list.Add([pscustomobject]@{ K=$kind; T=$target; Node=$node })
}
function Get-Exits([string]$sid, [int]$id, [bool]$strictConditions) {
    $t = $fileTable[$sid]; $node = $t.ByID[$id]
    $out = New-Object System.Collections.ArrayList
    if ($node.PSObject.Properties.Name -contains 'options') {
        foreach ($o in @($node.options)) {
            if ($o -and $o.jumpNodeID) { AddEdge $out 'N' ([string]$o.jumpNodeID) $id }
            if ($o -and $o.jumpStoryID) { AddEdge $out 'S' ([string]$o.jumpStoryID) $id }
        }
    }
    if ($node.check -and $node.check.against) {
        foreach ($p in 'critSuccess','success','hard','fail','critFail') {
            if ($node.check.$p) { AddEdge $out 'N' ([string]$node.check.$p) $id }
        }
    }
    if ($node.PSObject.Properties.Name -contains 'links') {
        foreach ($l in @($node.links)) {
            $skip = $false
            if ($strictConditions -and @($l.conditions).Count -gt 0) {
                foreach ($c in @($l.conditions)) {
                    if ($c.stat -like 'flag.*') { $fid = $c.stat -replace '^flag\.',''; if ($script:setFlags -notcontains $fid) { $skip = $true } }
                }
            }
            if (-not $skip) {
                if ($l.jumpNodeID) { AddEdge $out 'N' ([string]$l.jumpNodeID) $id }
                if ($l.jumpStoryID) { AddEdge $out 'S' ([string]$l.jumpStoryID) $id }
            }
        }
    }
    if ($node.isEnd -eq $true) { return $out }
    if ($node.PSObject.Properties.Name -contains 'jumpNodeID') { if ($node.jumpNodeID) { AddEdge $out 'N' ([string]$node.jumpNodeID) $id } }
    if ($node.PSObject.Properties.Name -contains 'jumpStoryID') { if ($node.jumpStoryID) { AddEdge $out 'S' ([string]$node.jumpStoryID) $id } }
    if ($node.nextNodeID) { AddEdge $out 'N' ([string]$node.nextNodeID) $id }
    if ($node.nextStoryID) { AddEdge $out 'S' ([string]$node.nextStoryID) $id }
    if ($out.Count -eq 0) {
        $i = $t.Order.IndexOf($id) + 1
        if ($i -lt $t.Order.Count) { AddEdge $out 'N' ([string]$t.Order[$i]) $id } else { AddEdge $out 'STOP' '' $id }
    }
    return $out
}
$script:setFlags = @()
foreach ($sid in $fileTable.Keys) { foreach ($n in $fileTable[$sid].Nodes) { $script:setFlags += @($n.setFlags) } }
$script:setFlags = @($script:setFlags | Where-Object { $_ } | Sort-Object -Unique)
Write-Host "setFlags anywhere: $($script:setFlags -join ',')"
$script:allSet = @{}
foreach ($sid in $fileTable.Keys) {
    foreach ($n in $fileTable[$sid].Nodes) {
        foreach ($f in @($n.setFlags)) { if ($f) { $script:allSet[$f] = "$sid node $($n.nodeID)" } }
        foreach ($f in @($n.clearFlags)) { if ($f -and -not $script:allSet.ContainsKey($f)) { $script:allSet[$f] = '' } }
    }
}

$startSID = @($fileTable.Keys | Where-Object { $fileTable[$_].File -eq $index.story })[0]
if (-not $startSID) { $startSID = 'intro' }
Write-Host "start storyID=$startSID (file=$($index.story))"
$global = New-Object System.Collections.Generic.HashSet[string]
$stack = New-Object System.Collections.Stack
$stack.Push("$startSID|$(EntryNode $startSID)"); [void]$global.Add("$startSID|$(EntryNode $startSID)")
while ($stack.Count -gt 0) {
    $cur = [string]$stack.Pop()
    $parts = $cur.Split('|'); $sid = $parts[0]; $id = [int]$parts[1]
    foreach ($e in (Get-Exits $sid $id $true)) {
        if ($e.K -eq 'STOP') { continue }
        if ($e.K -eq 'N') {
            $nid = [int]($e.T -replace '^#','')
            if (-not $fileTable[$sid].ByID.ContainsKey($nid)) { Write-Host "  [broken next node] $sid node $id -> node $nid"; continue }
            $key = "$sid|$nid"
            if ($global.Add($key)) { $stack.Push($key) }
        } else {
            $tsid = $e.T
            if (-not $tsid -or -not $fileTable.ContainsKey($tsid)) { Write-Host "  [broken story link] $sid node $id -> story '$tsid'"; continue }
            $key = "$tsid|$(EntryNode $tsid)"
            if ($global.Add($key)) { $stack.Push($key) }
        }
    }
}
Write-Host "`n=== reachable vs total per story (start from index; links whose flag never set treated unavailable) ==="
foreach ($sid in ($fileTable.Keys | Sort-Object)) {
    $t = $fileTable[$sid]
    $reach = @($t.Order | Where-Object { $global.Contains("$sid|$_") })
    $un = @($t.Order | Where-Object { -not $global.Contains("$sid|$_") })
    "--- $sid ($($t.File)): reachable $($reach.Count)/$($t.Order.Count); unreachable: $($un -join ',')"
}
Write-Host "`n=== endings ==="
foreach ($sid in ($fileTable.Keys | Sort-Object)) {
    foreach ($id in $fileTable[$sid].Order) {
        $n = $fileTable[$sid].ByID[$id]
        if ($n.isEnd -eq $true) {
            $state = if ($global.Contains("$sid|$id")) { 'REACHABLE' } else { 'dead' }
            $txt = if ($n.text) { $n.text.Substring(0, [Math]::Min(30, $n.text.Length)) } else { '<EMPTY>' }
            "  $sid node $id [$state] char='$($n.characterName)' text='$txt'"
        }
    }
}
Write-Host "`n=== flags set/never set (from story data only) ==="
foreach ($f in $script:allSet.Keys | Sort-Object) {
    $where = $script:allSet[$f]
    if ($where) { "SET   $f  @ $where" } else { "NEVER-SET $f (only cleared/declared)" }
}
Write-Host "`n=== character names per file ==="
foreach ($sid in ($fileTable.Keys | Sort-Object)) {
    $chars = @($fileTable[$sid].Nodes | ForEach-Object { $_.characterName } | Where-Object { $_ -and $_ -ne '旁白' } | Sort-Object -Unique)
    "$sid : $($chars -join ' / ')"
}
Write-Host "`n=== 设定人物在正文中的出现次数 ==="
$allText = ''
foreach ($sid in $fileTable.Keys) { $allText += (($fileTable[$sid].Nodes | ForEach-Object { $_.text }) -join "`n") + "`n" }
foreach ($name in @('塞莱特蕾雅','摩根','莫蕾蒂','西格莉卡','巴兹尔','莱恩','玛尼','基拉','威廉')) {
    "  $name : $(([regex]::Matches($allText, [regex]::Escape($name))).Count)"
}

