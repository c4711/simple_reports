# Crystal Reports corpus inventory (prototype). Runs in Windows PowerShell 5.1 (.NET Framework),
# because the Crystal SDK does not load in PowerShell 7. Writes one JSON file per report.
# Output contains corpus content (formulas, table names) -> keep it under /local (git-ignored).
param([string]$Root = $env:SR_CORPUS, [string]$Out = (Join-Path $PSScriptRoot '..\..\local\inventory\json'), [int]$Max = 100000)
if (-not $Root) { throw 'Set -Root or the SR_CORPUS environment variable to the .rpt corpus folder.' }
New-Item -ItemType Directory -Force $Out | Out-Null
$ErrorActionPreference = 'Continue'
[void][Reflection.Assembly]::Load('CrystalDecisions.CrystalReports.Engine, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.Shared, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.ReportAppServer.ReportDefModel, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.ReportAppServer.DataDefModel, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.ReportAppServer.ClientDoc, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')

function Describe-Report($doc, $isSub) {
    $r = [ordered]@{}
    $dd = $doc.DataDefinition
    $r.formulas = @($dd.FormulaFields | ForEach-Object { [ordered]@{ name = $_.Name; text = $_.Text } })
    $r.groups = @($dd.Groups | ForEach-Object { [ordered]@{ field = $_.ConditionField.FormulaName; condition = "$($_.GroupOptions.Condition)" } })
    $r.sortFields = @($dd.SortFields | ForEach-Object { "$($_.SortType)" })
    $r.params = @($dd.ParameterFields | ForEach-Object { [ordered]@{ name = $_.Name; type = "$($_.ParameterValueKind)"; kind = "$($_.ParameterType)"; multi = $_.EnableAllowMultipleValue; range = "$($_.DiscreteOrRangeKind)" } })
    $r.summaries = @($dd.SummaryFields | ForEach-Object { "$($_.Operation)" })
    $r.runningTotals = @($dd.RunningTotalFields | ForEach-Object { "$($_.Operation)" })
    $r.sqlExpressions = @($dd.SQLExpressionFields).Count
    $r.recordSelection = "$($dd.RecordSelectionFormula)"
    $r.groupSelection = "$($dd.GroupSelectionFormula)"
    $r.tables = @($doc.Database.Tables | ForEach-Object { [ordered]@{ name = $_.Name; location = $_.Location; class = $_.GetType().Name } })
    $r.links = @($doc.Database.Links).Count
    $sections = @()
    foreach ($s in $doc.ReportDefinition.Sections) {
        $f = $s.SectionFormat
        $objs = @()
        foreach ($o in $s.ReportObjects) {
            $od = [ordered]@{ kind = "$($o.Kind)"; type = $o.GetType().Name }
            $of = $o.ObjectFormat
            $od.canGrow = $of.EnableCanGrow; $od.suppress = $of.EnableSuppress; $od.keepTogether = $of.EnableKeepTogether
            $od.closeAtPageBreak = $null
            if ($o.Kind -eq 'FieldObject' -or $o.Kind -eq 'FieldHeadingObject') {
                try { $od.dataSource = $o.DataSource.FormulaName; $od.fieldKind = "$($o.DataSource.Kind)"; $od.valueType = "$($o.DataSource.ValueType)" } catch {}
                try { $od.font = $o.Font.Name; $od.size = $o.Font.Size } catch {}
            }
            if ($o.Kind -eq 'TextObject') { try { $od.font = $o.Font.Name; $od.size = $o.Font.Size; $od.text = $o.Text } catch {} }
            if ($o.Kind -eq 'LineObject' -or $o.Kind -eq 'BoxObject') { try { $od.endSection = $o.EndSectionName; $od.sameSection = ($o.EndSectionName -eq $s.Name) } catch {} }
            if ($o.Kind -eq 'SubreportObject') { try { $od.subreport = $o.SubreportName; $od.onDemand = $o.EnableOnDemand } catch {} }
            $objs += $od
        }
        $sections += [ordered]@{ name = $s.Name; kind = "$($s.Kind)"; height = $s.Height; suppress = $f.EnableSuppress; newPageBefore = $f.EnableNewPageBefore; newPageAfter = $f.EnableNewPageAfter; keepTogether = $f.EnableKeepTogether; underlay = $f.EnableUnderlaySection; suppressBlank = $f.EnableSuppressIfBlank; resetPageNo = $f.EnableResetPageNumberAfter; objects = $objs }
    }
    $r.sections = $sections
    if (-not $isSub) {
        $po = $doc.PrintOptions
        $r.page = [ordered]@{ paper = "$($po.PaperSize)"; orientation = "$($po.PaperOrientation)"; w = $po.PageContentWidth; h = $po.PageContentHeight }
        # conditional formulas via RAS
        try {
            $list = New-Object System.Collections.ArrayList
            function Grab($cat, $coll) {
                if (-not $coll) { return }
                for ($k = 0; $k -lt 64; $k++) { try { $x = $coll[$k]; if ($x -and $x.Text) { [void]$list.Add([ordered]@{ cat = $cat; idx = $k; text = $x.Text }) } } catch {} }
            }
            $rcd = $doc.ReportClientDocument
            foreach ($area in $rcd.ReportDefinition.Areas) {
                foreach ($sec in $area.Sections) {
                    try { Grab 'section' $sec.Format.ConditionFormulas } catch {}
                    foreach ($ro in $sec.ReportObjects) {
                        $t = $ro.GetType().Name
                        try { Grab "obj" $ro.Format.ConditionFormulas } catch {}
                        try { Grab "font" $ro.FontColor.ConditionFormulas } catch {}
                        try { Grab "border" $ro.Border.ConditionFormulas } catch {}
                        try { Grab "common" $ro.FieldFormat.CommonFormat.ConditionFormulas } catch {}
                        try { Grab "numeric" $ro.FieldFormat.NumericFormat.ConditionFormulas } catch {}
                        try { Grab "date" $ro.FieldFormat.DateFormat.ConditionFormulas } catch {}
                    }
                }
            }
            $r.conditionals = @($list)
        } catch { $r.rasError = "$_" }
    }
    return $r
}

$files = Get-ChildItem $Root -Recurse -File -Filter *.rpt | Select-Object -First $Max
$i = 0
foreach ($file in $files) {
    $i++
    $target = Join-Path $Out ($file.BaseName + '.json')
    if (Test-Path $target) { continue }
    $res = [ordered]@{ file = $file.Name; size = $file.Length }
    $doc = New-Object CrystalDecisions.CrystalReports.Engine.ReportDocument
    try {
        $doc.Load($file.FullName, [CrystalDecisions.Shared.OpenReportMethod]::OpenReportByTempCopy)
        $res.main = Describe-Report $doc $false
        $subs = @()
        foreach ($sr in $doc.Subreports) { $sd = Describe-Report $sr $true; $sd.name = $sr.Name; $subs += $sd }
        $res.subreports = $subs
    } catch { $res.error = "$($_.Exception.Message)" }
    finally { try { $doc.Close(); $doc.Dispose() } catch {} }
    $res | ConvertTo-Json -Depth 12 -Compress | Set-Content -Encoding UTF8 $target
    Write-Host "$i/$($files.Count) $($file.Name)"
}
