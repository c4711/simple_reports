<#
.SYNOPSIS
    Draws the logo of the sample application "Krümel & Kringel" (samples\Bakery\data\logo.png): a glazed ring with sprinkles.

.DESCRIPTION
    Own artwork, drawn with System.Drawing; run again only to change the logo. The sprinkles come from a fixed seed, so
    the picture is the same on every run. Runs in Windows PowerShell 5.1 and PowerShell 7 (Windows).
#>
[CmdletBinding()]
param([string]$Path)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 does not know $PSScriptRoot in parameter defaults.
if (-not $Path) { $Path = Join-Path $PSScriptRoot '../samples/Bakery/data/logo.png' }
Add-Type -AssemblyName System.Drawing
$size = 600
$bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$bitmap.SetResolution(300, 300)
$g = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::White)

    function New-Brush([string]$Color) { New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($Color)) }
    function Add-Circle([double]$X, [double]$Y, [double]$Radius, [string]$Color) {
        $g.FillEllipse((New-Brush $Color), [single]($X - $Radius), [single]($Y - $Radius), [single](2 * $Radius), [single](2 * $Radius))
    }

    Add-Circle 300 300 285 '#C98B4B'                      # dough
    Add-Circle 300 300 272 '#DDA564'
    for ($i = 0; $i -lt 14; $i++) {                       # glaze with a wavy edge
        $a = 2 * [Math]::PI * $i / 14
        Add-Circle (300 + 205 * [Math]::Cos($a)) (300 + 205 * [Math]::Sin($a)) 56 '#E86A92'
    }
    Add-Circle 300 300 222 '#E86A92'

    $random = New-Object System.Random 20261130           # sprinkles
    $colors = '#FFFFFF', '#FFD166', '#7BD3C4', '#5B3A29', '#B388EB'
    for ($i = 0; $i -lt 46; $i++) {
        $a = 2 * [Math]::PI * ($i + 0.6 * $random.NextDouble()) / 46
        $r = 132 + 92 * $random.NextDouble()
        $state = $g.Save()
        $g.TranslateTransform([single](300 + $r * [Math]::Cos($a)), [single](300 + $r * [Math]::Sin($a)))
        $g.RotateTransform([single](360 * $random.NextDouble()))
        $pen = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml($colors[$i % $colors.Count])), 11
        $pen.StartCap = $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($pen, -13, 0, 13, 0)
        $g.Restore($state)
    }

    Add-Circle 300 300 98 '#C98B4B'                       # hole
    Add-Circle 300 300 84 '#FFFFFF'
    $bitmap.Save([System.IO.Path]::GetFullPath($Path), [System.Drawing.Imaging.ImageFormat]::Png)
    # The copy next to the report files, for sr validate and sr render on them.
    $reports = Join-Path $PSScriptRoot '..\samples\Bakery\Reports\logo.png'
    if (-not $PSBoundParameters.ContainsKey('Path')) { Copy-Item $Path $reports }
}
finally {
    $g.Dispose()
    $bitmap.Dispose()
}
Write-Host "Written: $Path"
