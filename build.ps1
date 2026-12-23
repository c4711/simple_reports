<#
.SYNOPSIS
    Single entry point for building, testing and packing SimpleReports (architecture AD22).

.DESCRIPTION
    Steps:
      1. install the git hooks and run the corpus check (risk RK12);
      2. check the .NET SDK pinned by global.json;
      3. restore and build every target framework; CrystalBridge (tools\SimpleReports.CrystalBridge, not in the solution)
         when the SAP Crystal runtime is installed;
      4. run the automated test suites on every target framework (net48, net10.0),
         without the long-running "Full" category unless -Full is given;
      5. run the print tests (T-GDI, Category=Print) through the "Microsoft Print to PDF" printer; skipped with a
         warning when that printer is not installed;
      6. run the x86 host smoke test (T-HOST-01) and the SQL integration suite (T-SQL) against
         SQL Server Express; both are skipped with a warning when it is not reachable, unless -RequireSql;
      7. pack the product libraries into artifacts\packages and scan them for native binaries and
         unexpected dependencies (T-HOST-02, tools\check-packages.ps1) (-Pack or -Publish);
      8. copy the packages to the local feed in SR_LOCAL_FEED (-Publish).

    Runs in Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
    .\build.ps1
    .\build.ps1 -RequireSql
    .\build.ps1 -Full
    .\build.ps1 -Pack
    .\build.ps1 -Publish -Version 0.1.0
    .\build.ps1 -Configuration Debug -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$SkipTests,

    # Fail instead of skipping when SQL Server Express is not reachable (test plan section 11.1).
    [switch]$RequireSql,

    # Fail instead of skipping when external e-invoice validators (veraPDF / Mustang) are not configured (test plan section 11.2).
    [switch]$RequireEInvoice,

    # Also run the tests in the "Full" category: performance, memory and long fuzzing (test plan section 3).
    [switch]$Full,

    # Pack the product libraries into artifacts\packages.
    [switch]$Pack,

    # Pack and copy the packages to the local feed (SR_LOCAL_FEED). Needs -Version.
    [switch]$Publish,

    # Package version, e.g. 0.1.0 or 0.2.0-preview.1. Default: 0.1.0-dev from Directory.Build.props.
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = $PSScriptRoot
$solution = Join-Path $root 'SimpleReports.sln'
$packages = Join-Path $root 'artifacts\packages'

function Invoke-Native {
    param([string]$Exe, [string[]]$Arguments)
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "'$Exe $($Arguments -join ' ')' failed with exit code $LASTEXITCODE."
    }
}

function Write-Step([string]$Name) {
    Write-Host ''
    Write-Host "=== $Name ===" -ForegroundColor Cyan
}

if ($Publish -and -not $Version) {
    throw '-Publish needs -Version: the hosts reference fixed package versions (spec section 17).'
}
if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$') {
    throw "Invalid -Version '$Version'. Use major.minor.patch with an optional suffix, e.g. 0.2.0-preview.1."
}
$versionArgs = @()
if ($Version) { $versionArgs = @("-p:Version=$Version") }

$watch = [System.Diagnostics.Stopwatch]::StartNew()

Write-Step 'Git hooks'
if (Test-Path (Join-Path $root '.git')) {
    $hooksPath = git -C $root config --get core.hooksPath
    if ($hooksPath -ne 'tools/git-hooks') {
        Invoke-Native git @('-C', $root, 'config', 'core.hooksPath', 'tools/git-hooks')
        Write-Host 'Installed: core.hooksPath = tools/git-hooks'
    } else {
        Write-Host 'Already installed.'
    }
} else {
    Write-Host 'Not a git working tree; skipped.'
}

Write-Step 'Corpus check'
& (Join-Path $root 'tools\check-corpus.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Corpus check failed.' }

Write-Step '.NET SDK'
$pinned = (Get-Content (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
$sdk = & dotnet --version
if ($LASTEXITCODE -ne 0) {
    throw "The .NET SDK $pinned pinned in global.json is not installed (or a later patch of it). Run tools\setup-devpc.ps1."
}
Write-Host "SDK $sdk (global.json: $pinned)"

Write-Step 'Restore'
Invoke-Native dotnet (@('restore', $solution, '--nologo') + $versionArgs)

Write-Step "Build ($Configuration)"
Invoke-Native dotnet (@('build', $solution, '--no-restore', '--nologo', '-c', $Configuration) + $versionArgs)

# Architecture 13.2: CrystalBridge needs the SAP Crystal runtime in the GAC, so it is not in the solution.
Write-Step 'CrystalBridge'
$crystalGac = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\CrystalDecisions.CrystalReports.Engine'
if (Test-Path (Join-Path $crystalGac 'v4.0_13.0.4000.0__692fbea5521e1304')) {
    Invoke-Native dotnet (@('build', (Join-Path $root 'tools\SimpleReports.CrystalBridge\SimpleReports.CrystalBridge.csproj'), '--nologo', '-c', $Configuration) + $versionArgs)
} else {
    Write-Warning 'CrystalBridge skipped: the SAP Crystal runtime 13.0.4000.0 is not in the GAC (dev PC only).'
}

if ($SkipTests) {
    Write-Step 'Tests skipped (-SkipTests)'
} else {
    # dotnet test runs every target framework of each test project (net48, net10.0).
    Write-Step ($(if ($Full) { 'Test (all, -Full)' } else { 'Test' }))
    # The SQL integration suite (Category=Sql), print tests (Category=Print), and external e-invoice validator suite (Category=EInvoice) run in their own steps below.
    $testArgs = @('test', $solution, '--no-build', '--nologo', '-c', $Configuration)
    if ($Full) { $testArgs += @('--filter', 'Category!=Sql&Category!=Print&Category!=EInvoice') } else { $testArgs += @('--filter', 'Category!=Full&Category!=Sql&Category!=Print&Category!=EInvoice') }
    Invoke-Native dotnet $testArgs

    # T-GDI-01, -05, -07, the print case of T-API-05 and the sample application's reprint (BK-R15) print through the 600 dpi GDI printer path of K3 into PDF files.
    Write-Step 'Print (T-GDI)'
    Add-Type -AssemblyName System.Drawing
    $pdfPrinter = 'Microsoft Print to PDF'
    if ([System.Drawing.Printing.PrinterSettings]::InstalledPrinters -contains $pdfPrinter) {
        foreach ($project in @('tests\SimpleReports.WinForms.Tests\SimpleReports.WinForms.Tests.csproj', 'tests\SimpleReports.Tests\SimpleReports.Tests.csproj', 'tests\Bakery.Tests\Bakery.Tests.csproj')) {
            Invoke-Native dotnet @('test', (Join-Path $root $project), '--no-build', '--nologo', '-m:1', '-c', $Configuration, '--filter', 'Category=Print')
        }
    } else {
        Write-Warning "Print tests skipped: the printer '$pdfPrinter' is not installed (Windows feature Printing-PrintToPDFServices-Features)."
    }

    # T-HOST-01: the x86 VB.NET host app against SQL Server Express (SR_TEST_SQLSERVER, default .\SQLEXPRESS).
    # Exit code 2 means the server is not reachable; the SQL suite is then skipped as well.
    Write-Step 'Host smoke (x86)'
    $smoke = Join-Path $root "tests\HostSmoke.VB\bin\$Configuration\net48\HostSmoke.VB.exe"
    & $smoke $root (Join-Path $root 'TestResults\hostsmoke')
    $sqlReachable = $true
    switch ($LASTEXITCODE) {
        0 { }
        2 {
            if ($RequireSql) { throw 'Host smoke: SQL Server is not reachable and -RequireSql is set.' }
            Write-Warning 'Host smoke skipped: SQL Server Express is not reachable (set SR_TEST_SQLSERVER or run tools\setup-devpc.ps1).'
            $sqlReachable = $false
        }
        default { throw "Host smoke failed with exit code $LASTEXITCODE." }
    }

    # T-SQL-01..08 against SQL Server Express (test plan section 4.5), on net48 and net10.0; sr render --database (WP12); T-BK-10 (WP19); T-SYN-01/02/04 (WP18).
    Write-Step 'SQL integration (T-SQL)'
    if ($sqlReachable) {
        foreach ($project in @('tests\SimpleReports.Data.SqlServer.Tests\SimpleReports.Data.SqlServer.Tests.csproj', 'tests\SimpleReports.Cli.Tests\SimpleReports.Cli.Tests.csproj', 'tests\Bakery.Tests\Bakery.Tests.csproj', 'tests\SimpleReports.Synth.Tests\SimpleReports.Synth.Tests.csproj')) {
            Invoke-Native dotnet @('test', (Join-Path $root $project), '--no-build', '--nologo', '-c', $Configuration, '--filter', 'Category=Sql')
        }
    } else {
        Write-Warning 'SQL integration skipped: SQL Server Express is not reachable.'
    }

    # T-EI-01 (WP28) & T-EI-04/05 (WP29): optional dev-only external e-invoice validators (veraPDF / Mustang, test plan section 11.2).
    Write-Step 'E-Invoice (T-EI)'
    $veraPdfPath = $env:SR_VERAPDF
    $mustangJarPath = $env:SR_MUSTANG_JAR
    $einvoiceConfig = Join-Path $root 'local\einvoice.json'
    if (Test-Path $einvoiceConfig) {
        $eiCfg = Get-Content $einvoiceConfig -Raw | ConvertFrom-Json
        if (-not $veraPdfPath -and $eiCfg.PSObject.Properties['veraPdf']) { $veraPdfPath = $eiCfg.veraPdf }
        if (-not $mustangJarPath -and $eiCfg.PSObject.Properties['mustangJar']) { $mustangJarPath = $eiCfg.mustangJar }
    }
    if ($veraPdfPath -and (Test-Path $veraPdfPath)) {
        Invoke-Native dotnet @('test', (Join-Path $root 'tests\SimpleReports.Pdf.Tests\SimpleReports.Pdf.Tests.csproj'), '--no-build', '--nologo', '-c', $Configuration, '--filter', 'Category=EInvoice')
        if ($mustangJarPath -and (Test-Path $mustangJarPath)) {
            foreach ($project in @('tests\SimpleReports.ZugFerd.Tests\SimpleReports.ZugFerd.Tests.csproj', 'tests\Bakery.Tests\Bakery.Tests.csproj')) {
                Invoke-Native dotnet @('test', (Join-Path $root $project), '--no-build', '--nologo', '-c', $Configuration, '--filter', 'Category=EInvoice')
            }
        } else {
            if ($RequireEInvoice) { throw 'E-Invoice tests: Mustang CLI JAR is not configured or not found and -RequireEInvoice is set (configure local\einvoice.json or SR_MUSTANG_JAR).' }
            Write-Warning 'E-Invoice Schematron tests skipped: Mustang CLI JAR is not configured (set SR_MUSTANG_JAR or local\einvoice.json; test plan section 11.2).'
        }
    } else {
        if ($RequireEInvoice) { throw 'E-Invoice tests: veraPDF is not configured or not found and -RequireEInvoice is set (configure local\einvoice.json or SR_VERAPDF).' }
        Write-Warning 'E-Invoice tests skipped: veraPDF is not configured (set SR_VERAPDF or local\einvoice.json; test plan section 11.2).'
    }

    # T-PERF-01..05 (WP17, test plan section 4.9): run only with -Full.
    # Invokes the compiled net48 x86 exe directly so 32-bit Windows host memory/speed are measured (IntPtr.Size == 4).
    if ($Full) {
        Write-Step 'Performance & memory (T-PERF)'
        $baseline = Join-Path $root 'tests\perf\baseline.json'
        $benchNet48 = Join-Path $root "tests\SimpleReports.Benchmarks\bin\$Configuration\net48\SimpleReports.Benchmarks.exe"
        $benchNet10 = Join-Path $root "tests\SimpleReports.Benchmarks\bin\$Configuration\net10.0\SimpleReports.Benchmarks.exe"
        Invoke-Native $benchNet48 @('--check', 'all', '--baseline', $baseline)
        Invoke-Native $benchNet10 @('--check', 'all', '--baseline', $baseline)

        # T-PERF-07: the PDF renderer against its own stored times. The comparison with PDFsharp (T-PERF-06, -08) runs on demand:
        # SimpleReports.Benchmarks.exe --pdf all --candidate product --limit 0.5
        Write-Step 'PDF renderer against its baseline (T-PERF-07)'
        Invoke-Native $benchNet48 @('--pdf-check', 'all', '--baseline', $baseline)
        Invoke-Native $benchNet10 @('--pdf-check', 'all', '--baseline', $baseline)
    }
}

if ($Pack -or $Publish) {
    Write-Step 'Pack'
    if (Test-Path $packages) { Remove-Item -Recurse -Force $packages }
    Invoke-Native dotnet (@('pack', $solution, '--no-build', '--nologo', '-c', $Configuration, '-o', $packages) + $versionArgs)
    Get-ChildItem $packages -Filter *.nupkg | ForEach-Object { Write-Host "  $($_.Name)" }

    # T-HOST-02: no native binaries and no unexpected dependencies in any shipped package.
    Write-Step 'Package scan (T-HOST-02)'
    & (Join-Path $root 'tools\check-packages.ps1') -PackageFolder $packages
    if ($LASTEXITCODE -ne 0) { throw 'Package scan failed: a package contains native or non-AnyCPU binaries or has an unexpected dependency.' }
}

if ($Publish) {
    Write-Step 'Publish to the local feed'
    $feed = $env:SR_LOCAL_FEED
    if (-not $feed) { throw 'SR_LOCAL_FEED is not set (architecture AD22). Run tools\setup-devpc.ps1 or set it to the feed folder.' }
    $feedFull = [System.IO.Path]::GetFullPath($feed)
    $rootFull = [System.IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
    if ($feedFull.StartsWith($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "SR_LOCAL_FEED must lie outside the repository: $feedFull"
    }
    if (-not (Test-Path $feedFull)) { New-Item -ItemType Directory -Path $feedFull | Out-Null }
    $nupkgs = @(Get-ChildItem $packages -Filter *.nupkg)
    # A version in the feed is immutable: hosts and their NuGet caches would never see a changed package.
    $existing = @($nupkgs | Where-Object { Test-Path (Join-Path $feedFull $_.Name) })
    if ($existing.Count -gt 0) {
        throw "Version $Version is already in the feed ($($existing.Name -join ', ')). Choose a new -Version."
    }
    foreach ($nupkg in $nupkgs) {
        Copy-Item $nupkg.FullName $feedFull
        Write-Host "  $($nupkg.Name) -> $feedFull"
    }
}

Write-Host ''
Write-Host ("Build succeeded in {0:N1} s." -f $watch.Elapsed.TotalSeconds) -ForegroundColor Green
