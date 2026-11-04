param([string]$Dir)
$files = Get-ChildItem $Dir -Filter *.json
$reports = foreach ($f in $files) { Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json }
$ok = @($reports | Where-Object { -not $_.error })
$err = @($reports | Where-Object { $_.error })
"Reports: $($reports.Count)  ok: $($ok.Count)  errors: $($err.Count)"
$err | Group-Object error | ForEach-Object { "  ERR x$($_.Count): $($_.Name)" }

# helper: count of reports using a predicate, and total occurrences
$CNT = @{}; $REPS = @{}
function Add($key, $rep, $n = 1) { $script:CNT[$key] += $n; if (-not $script:REPS.ContainsKey($key)) { $script:REPS[$key] = New-Object 'System.Collections.Generic.HashSet[string]' }; [void]$script:REPS[$key].Add($rep) }

$funcs = @{}; $fRep = @{}
$kw = 'if','then','else','and','or','not','in','to','select','case','default','local','global','shared','numbervar','stringvar','datevar','booleanvar','currencyvar','datetimevar','timevar','whileprintingrecords','whilereadingrecords','beforereadingrecords','evaluateafter','true','false','crred','crblack','crblue','crgreen','crnocolor','crsilver','crwhite','crteal','crmaroon','crnavy','crgray','cryellow','pagenumber','totalpagecount','printdate','printtime','recordnumber','groupnumber','currentdate','currentdatetime','datadate','do','while','for','step','exit','nextisnull','previousisnull','is','like','startswith','mod','formula','dim','as','end','next','return'
function ScanFormula($text, $rep, $ctx) {
    if (-not $text) { return }
    $t = [regex]::Replace($text, '//[^\r\n]*', '')
    $t = [regex]::Replace($t, '"[^"]*"', '""')
    $t = [regex]::Replace($t, "'[^'\r\n]*'", "''")
    $t = [regex]::Replace($t, '\{[^}]*\}', 'X')
    if ($t -match '(?im)^\s*formula\s*=') { Add 'formula:basicSyntax' $rep }
    foreach ($k in 'whileprintingrecords','whilereadingrecords','evaluateafter','global','shared','nextisnull','previousisnull','pagenumber','totalpagecount','do','while','for','next','previous','array','redim','split','join') { if ($t -match "(?i)\b$k\b") { Add "formula:kw:$k" $rep } }
    if ($t -match '(?i)\b(numbervar|stringvar|datevar|booleanvar|currencyvar|datetimevar)\b') { Add 'formula:variables' $rep }
    if ($t -match '(?i)\blocal\b') { Add 'formula:localVar' $rep }
    if ($t -match '(?i)\bselect\b') { Add 'formula:selectCase' $rep }
    if ($text -match '\{\?') { Add 'formula:refParam' $rep }
    if ($text -match '\{#') { Add 'formula:refRunningTotal' $rep }
    if ($text -match '\{@') { Add 'formula:refFormula' $rep }
    foreach ($m in [regex]::Matches($t, '(?i)\b([a-z_][a-z0-9_]*)\s*\(')) {
        $n = $m.Groups[1].Value.ToLower()
        if ($kw -contains $n) { continue }
        $script:funcs[$n] += 1
        if (-not $script:fRep.ContainsKey($n)) { $script:fRep[$n] = New-Object 'System.Collections.Generic.HashSet[string]' }
        [void]$script:fRep[$n].Add($rep)
    }
}

$fonts = @{}; $pages = @{}; $special = @{}; $fieldKinds = @{}; $condKinds = @{}; $groupCond = @{}
$groupCounts = @(); $sectionCounts = @(); $objCounts = @()
foreach ($r in $ok) {
    $rep = $r.file
    $m = $r.main
    $pages["$($m.page.paper) $($m.page.orientation)"] += 1
    $all = @($m) + @($r.subreports | Where-Object { $_ })
    if (@($r.subreports).Count -gt 0) { Add 'subreports' $rep @($r.subreports).Count }
    $groupCounts += @($m.groups).Count
    $sectionCounts += @($m.sections).Count
    $oc = 0
    foreach ($d in $all) {
        $isSub = $d -ne $m
        foreach ($t in $d.tables) { Add "table:$($t.class)" $rep }
        if (@($d.tables).Count -gt 1) { Add 'multipleTables(joins)' $rep }
        if ($d.recordSelection) { Add 'recordSelection' $rep; ScanFormula $d.recordSelection $rep 'rs' }
        if ($d.groupSelection) { Add 'groupSelection' $rep; ScanFormula $d.groupSelection $rep 'gs' }
        foreach ($p in $d.params) { if ($p.name -and -not $p.name.StartsWith('Pm-')) { Add 'parameters' $rep; Add "param:type:$($p.type)" $rep; if ($p.multi) { Add 'param:multiValue' $rep }; if ($p.range -ne 'DiscreteValue') { Add "param:$($p.range)" $rep } } }
        foreach ($g in $d.groups) { Add 'groups' $rep; $groupCond[$g.condition] += 1 }
        foreach ($s in $d.summaries) { Add "summary:$s" $rep }
        foreach ($s in $d.runningTotals) { Add "runningTotal:$s" $rep }
        if ($d.sqlExpressions -gt 0) { Add 'sqlExpressions' $rep $d.sqlExpressions }
        foreach ($f in $d.formulas) { Add 'formulas' $rep; ScanFormula $f.text $rep 'f' }
        $kindCount = @{}
        foreach ($s in $d.sections) {
            $kindCount[$s.kind] += 1
            if ($s.suppress) { Add 'section:suppressStatic' $rep }
            if ($s.newPageBefore) { Add 'section:newPageBefore' $rep }
            if ($s.newPageAfter) { Add 'section:newPageAfter' $rep }
            if ($s.keepTogether) { Add 'section:keepTogether' $rep }
            if ($s.underlay) { Add 'section:underlay' $rep }
            if ($s.suppressBlank) { Add 'section:suppressBlank' $rep }
            if ($s.resetPageNo) { Add 'section:resetPageNumber' $rep }
            foreach ($o in $s.objects) {
                $oc++
                Add "object:$($o.kind)" $rep
                if ($o.canGrow) { Add 'object:canGrow' $rep }
                if ($o.suppress) { Add 'object:suppressStatic' $rep }
                if ($o.font) { $fonts[$o.font] += 1 }
                if ($o.fieldKind) { $fieldKinds[$o.fieldKind] += 1; if ($o.fieldKind -eq 'SpecialVarField') { $special[$o.dataSource] += 1 } }
                if ($o.kind -in 'LineObject','BoxObject' -and $o.endSection -and -not $o.sameSection) { Add "object:$($o.kind):spansSections" $rep }
                if ($o.kind -eq 'SubreportObject' -and $o.onDemand) { Add 'subreport:onDemand' $rep }
                if ($o.kind -eq 'TextObject' -and $o.text -match '\{') { Add 'text:embeddedField' $rep }
            }
        }
        foreach ($k in $kindCount.Keys) { if ($kindCount[$k] -gt 1 -and $k -in 'Detail','ReportHeader','ReportFooter','PageHeader','PageFooter') { Add "multipleSubsections:$k" $rep } }
        foreach ($c in $d.conditionals) { $condKinds["$($c.cat)[$($c.idx)]"] += 1; Add 'conditionalFormatting' $rep; ScanFormula $c.text $rep 'c' }
    }
    $objCounts += $oc
}
""
"=== Feature usage (reports using / total occurrences) ==="
$CNT.Keys | Sort-Object | ForEach-Object { "{0,-40} {1,5} {2,7}" -f $_, $REPS[$_].Count, $CNT[$_] }
""
"=== Group conditions ==="; $groupCond.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Groups per main report: max $(($groupCounts | Measure-Object -Maximum).Maximum), avg $([math]::Round(($groupCounts | Measure-Object -Average).Average,2))"
"=== Objects per report: max $(($objCounts | Measure-Object -Maximum).Maximum), avg $([math]::Round(($objCounts | Measure-Object -Average).Average,1))"
"=== Pages ==="; $pages.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Fonts ==="; $fonts.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Field kinds ==="; $fieldKinds.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Special fields ==="; $special.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Conditional formula slots (cat[idx]) ==="; $condKinds.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "  $($_.Key): $($_.Value)" }
"=== Functions (reports / calls) ==="; $funcs.GetEnumerator() | Sort-Object { $fRep[$_.Key].Count } -Descending | ForEach-Object { "  {0,-28} {1,4} {2,6}" -f $_.Key, $fRep[$_.Key].Count, $_.Value }
