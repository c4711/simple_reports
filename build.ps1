<#
.SYNOPSIS
    Single entry point for building and testing SimpleReports (architecture AD22).

.DESCRIPTION
    Steps: install the git hooks, corpus check, restore, build all target frameworks,
    run the automated tests on every target framework, run the x86 host smoke test.

    Phase 0b scope (implementation plan S1, S2): build and test only. Packing, -Full
    and the other suites follow in WP1.

    Runs in Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
    .\build.ps1
    .\build.ps1 -Configuration Debug -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$SkipTests,

    # Fail instead of skipping when SQL Server Express is not reachable (test plan section 11.1).
    [switch]$RequireSql
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = $PSScriptRoot
$solution = Join-Path $root 'SimpleReports.sln'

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

Write-Step 'Restore'
Invoke-Native dotnet @('restore', $solution, '--nologo')

Write-Step "Build ($Configuration)"
Invoke-Native dotnet @('build', $solution, '--no-restore', '--nologo', '-c', $Configuration)

if ($SkipTests) {
    Write-Step 'Tests skipped (-SkipTests)'
} else {
    # dotnet test runs every target framework of each test project (net48 and net8.0).
    Write-Step 'Test'
    Invoke-Native dotnet @('test', $solution, '--no-build', '--nologo', '-c', $Configuration)

    # T-HOST-01: the x86 VB.NET host app against SQL Server Express (SR_TEST_SQLSERVER, default .\SQLEXPRESS).
    Write-Step 'Host smoke (x86)'
    $smoke = Join-Path $root "tests\HostSmoke.VB\bin\$Configuration\net48\HostSmoke.VB.exe"
    & $smoke $root (Join-Path $root 'TestResults\hostsmoke')
    switch ($LASTEXITCODE) {
        0 { }
        2 {
            if ($RequireSql) { throw 'Host smoke: SQL Server is not reachable and -RequireSql is set.' }
            Write-Warning 'Host smoke skipped: SQL Server Express is not reachable (set SR_TEST_SQLSERVER or install it).'
        }
        default { throw "Host smoke failed with exit code $LASTEXITCODE." }
    }
}

Write-Host ''
Write-Host ("Build succeeded in {0:N1} s." -f $watch.Elapsed.TotalSeconds) -ForegroundColor Green
