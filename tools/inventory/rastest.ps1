param([string]$File)
[void][Reflection.Assembly]::Load('CrystalDecisions.CrystalReports.Engine, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.Shared, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.ReportAppServer.ReportDefModel, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
[void][Reflection.Assembly]::Load('CrystalDecisions.ReportAppServer.ClientDoc, Version=13.0.4000.0, Culture=neutral, PublicKeyToken=692fbea5521e1304')
$doc = New-Object CrystalDecisions.CrystalReports.Engine.ReportDocument
$doc.Load($File)
$rcd = $doc.ReportClientDocument
$n = 0
foreach ($area in $rcd.ReportDefinition.Areas) {
  foreach ($sec in $area.Sections) {
    $cfs = $sec.Format.ConditionFormulas
    if ($n -eq 0) { "ConditionFormulas type: " + $cfs.GetType().FullName; "Count: " + $cfs.Count; ($cfs | Get-Member -MemberType Method,Property | Select-Object -ExpandProperty Name) -join ',' }
    $n++
    foreach ($ro in $sec.ReportObjects) {
      $c = $ro.Format.ConditionFormulas
      for ($k = 0; $k -lt 40; $k++) { try { $x = $c[$k]; if ($x -and $x.Text) { "OBJ $($ro.Name) [$k]: $($x.Text)" } } catch {} }
    }
    for ($k = 0; $k -lt 40; $k++) { try { $x = $cfs[$k]; if ($x -and $x.Text) { "SEC $($sec.Name) [$k]: $($x.Text)" } } catch {} }
  }
}
$doc.Close()
