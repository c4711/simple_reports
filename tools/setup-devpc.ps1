<#
.SYNOPSIS
    Checks and prepares the dev PC for building, testing and the Crystal parity runs (architecture AD22, risk RK8).

.DESCRIPTION
    Idempotent. Each check prints OK, MISSING or WARN; the script exits with 1 if a required item is missing.

    Required for build.ps1:
      - the .NET SDK pinned in global.json (or a later patch) and the .NET 10 runtime (net10.0 builds and tests);
      - the Liberation fonts in /fonts (tests never use installed fonts);
      - the git hooks (core.hooksPath = tools/git-hooks).
    Required for build.ps1 -RequireSql (T-HOST-01, SQL integration tests):
      - SQL Server Express reachable with Windows authentication (SR_TEST_SQLSERVER, default .\SQLEXPRESS)
        and allowed to create databases (the tests create and drop their own databases).
    Optional:
      - SR_LOCAL_FEED, the folder feed for the host applications (build.ps1 -Publish);
      - the SAP Crystal runtime 13.0.39 in the GAC (CrystalBridge, parity runs; dev PC only);
      - local/denylist.txt for the corpus check (RK12).

    Runs in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER InstallSqlExpress
    Installs SQL Server 2022 Express with winget if no instance is reachable.

.PARAMETER LocalFeed
    Creates this folder and stores it in the user environment variable SR_LOCAL_FEED.

.EXAMPLE
    .\tools\setup-devpc.ps1
    .\tools\setup-devpc.ps1 -LocalFeed D:\nuget-feed
    .\tools\setup-devpc.ps1 -InstallSqlExpress
#>
[CmdletBinding()]
param(
    [switch]$InstallSqlExpress,
    [string]$LocalFeed
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$script:missing = 0

function Write-Result([string]$Status, [string]$Item, [string]$Detail) {
    $color = switch ($Status) { 'OK' { 'Green' } 'WARN' { 'Yellow' } default { 'Red' } }
    Write-Host ('{0,-8}' -f $Status) -ForegroundColor $color -NoNewline
    Write-Host ('{0,-28} {1}' -f $Item, $Detail)
    if ($Status -eq 'MISSING') { $script:missing++ }
}

function Test-SqlServer([string]$Server) {
    try {
        $connection = New-Object System.Data.SqlClient.SqlConnection("Server=$Server;Database=master;Integrated Security=true;Connect Timeout=5")
        $connection.Open()
        try {
            $command = $connection.CreateCommand()
            $command.CommandText = "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64)), HAS_PERMS_BY_NAME(NULL, NULL, 'CREATE ANY DATABASE')"
            $reader = $command.ExecuteReader()
            [void]$reader.Read()
            $result = [pscustomobject]@{ Version = $reader.GetString(0); CanCreate = ($reader.GetInt32(1) -eq 1) }
            $reader.Close()
            return $result
        } finally {
            $connection.Close()
        }
    } catch {
        return $null
    }
}

Write-Host "Dev PC check for $root"
Write-Host ''

# --- .NET SDK and runtimes -----------------------------------------------------------------------
$pinned = (Get-Content (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
# latestPatch stays in the feature band: 10.0.404 does not serve a pinned 10.0.115 (band 10.0.1xx).
$pinnedBand = $pinned.Substring(0, $pinned.Length - 2)
$sdks = @()
if (Get-Command dotnet -ErrorAction SilentlyContinue) { $sdks = @(& dotnet --list-sdks) }
$matching = @($sdks | Where-Object { $_ -match "^$([regex]::Escape($pinnedBand))\d\d " -and [version](($_ -split ' ')[0]) -ge [version]$pinned })
if ($matching.Count -gt 0) {
    Write-Result 'OK' '.NET SDK' (($matching[-1] -split ' ')[0] + " (global.json: $pinned)")
} else {
    Write-Result 'MISSING' '.NET SDK' "$pinned or a later patch of band ${pinnedBand}xx: https://builds.dotnet.microsoft.com/dotnet/Sdk/$pinned/dotnet-sdk-$pinned-win-x64.exe"
}

$runtimes = @()
if (Get-Command dotnet -ErrorAction SilentlyContinue) { $runtimes = @(& dotnet --list-runtimes) }
$net10 = @($runtimes | Where-Object { $_ -match '^Microsoft\.NETCore\.App 10\.' })
if ($net10.Count -gt 0) {
    Write-Result 'OK' '.NET 10 runtime (x64)' (($net10[-1] -split ' ')[1])
} else {
    Write-Result 'MISSING' '.NET 10 runtime (x64)' 'needed for the net10.0 tests: it comes with the .NET 10 SDK'
}

$release = 0
try { $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release).Release } catch { }
if ($release -ge 528040) {
    Write-Result 'OK' '.NET Framework 4.8' "release $release"
} else {
    Write-Result 'MISSING' '.NET Framework 4.8' 'needed for the net48 tests and the x86 host smoke test'
}

# --- Fonts ---------------------------------------------------------------------------------------
$fonts = Join-Path $root 'fonts'
$liberation = @(Get-ChildItem $fonts -Filter 'Liberation*.ttf' -ErrorAction SilentlyContinue)
$microsoft = @(Get-ChildItem $fonts -Include 'arial*.ttf', 'times*.ttf', 'micross.ttf' -Recurse -ErrorAction SilentlyContinue)
if ($liberation.Count -ge 8 -and $microsoft.Count -eq 0) {
    Write-Result 'OK' 'Test fonts (/fonts)' "$($liberation.Count) Liberation files"
} elseif ($microsoft.Count -gt 0) {
    Write-Result 'MISSING' 'Test fonts (/fonts)' "Microsoft fonts must not be in the repository: $($microsoft.Name -join ', ')"
} else {
    Write-Result 'MISSING' 'Test fonts (/fonts)' 'Liberation Sans and Serif (regular, bold, italic, bold italic) expected'
}

# --- Git hooks -----------------------------------------------------------------------------------
if (Test-Path (Join-Path $root '.git')) {
    $hooksPath = git -C $root config --get core.hooksPath
    if ($hooksPath -ne 'tools/git-hooks') {
        git -C $root config core.hooksPath tools/git-hooks
        Write-Result 'OK' 'Git hooks' 'installed (core.hooksPath = tools/git-hooks)'
    } else {
        Write-Result 'OK' 'Git hooks' 'core.hooksPath = tools/git-hooks'
    }
}

$denyList = Join-Path $root 'local\denylist.txt'
if (Test-Path $denyList) {
    Write-Result 'OK' 'Corpus deny-list' 'local\denylist.txt'
} else {
    Write-Result 'WARN' 'Corpus deny-list' 'local\denylist.txt missing: the corpus check only checks file extensions'
}

# --- SQL Server Express --------------------------------------------------------------------------
$server = if ($env:SR_TEST_SQLSERVER) { $env:SR_TEST_SQLSERVER } else { '.\SQLEXPRESS' }
$sql = Test-SqlServer $server
if (-not $sql -and $InstallSqlExpress) {
    Write-Host "Installing SQL Server 2022 Express with winget ..."
    winget install --id Microsoft.SQLServer.2022.Express --exact --accept-package-agreements --accept-source-agreements
    $sql = Test-SqlServer $server
}
if ($sql -and $sql.CanCreate) {
    Write-Result 'OK' 'SQL Server Express' "$server, version $($sql.Version)"
} elseif ($sql) {
    Write-Result 'MISSING' 'SQL Server Express' "$server is reachable, but the current user may not create databases"
} else {
    Write-Result 'MISSING' 'SQL Server Express' "$server not reachable (Windows authentication). Use -InstallSqlExpress or set SR_TEST_SQLSERVER"
}

# --- Local package feed --------------------------------------------------------------------------
if ($LocalFeed) {
    $feedFull = [System.IO.Path]::GetFullPath($LocalFeed)
    if ($feedFull.StartsWith($root.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "The local feed must lie outside the repository: $feedFull"
    }
    if (-not (Test-Path $feedFull)) { New-Item -ItemType Directory -Path $feedFull | Out-Null }
    [Environment]::SetEnvironmentVariable('SR_LOCAL_FEED', $feedFull, 'User')
    $env:SR_LOCAL_FEED = $feedFull
}
if ($env:SR_LOCAL_FEED -and (Test-Path $env:SR_LOCAL_FEED)) {
    Write-Result 'OK' 'Local feed (SR_LOCAL_FEED)' $env:SR_LOCAL_FEED
} else {
    Write-Result 'WARN' 'Local feed (SR_LOCAL_FEED)' 'not set; needed for build.ps1 -Publish (use -LocalFeed <folder>)'
}

# --- Crystal runtime (dev tooling only) ----------------------------------------------------------
$gac = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\CrystalDecisions.CrystalReports.Engine'
$crystal = @(Get-ChildItem $gac -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'v4.0_13.0.4000.0*' })
if ($crystal.Count -gt 0) {
    Write-Result 'OK' 'Crystal runtime (optional)' 'CrystalDecisions 13.0.4000.0 in the GAC'
} else {
    Write-Result 'WARN' 'Crystal runtime (optional)' 'not found; only needed for CrystalBridge and the parity runs'
}

Write-Host ''
if ($script:missing -gt 0) {
    Write-Host "$($script:missing) required item(s) missing." -ForegroundColor Red
    exit 1
}
Write-Host 'The dev PC is ready.' -ForegroundColor Green
exit 0
