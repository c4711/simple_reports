<#
.SYNOPSIS
    Fails if corpus material is about to enter the repository (test plan section 10, risk RK12).

.DESCRIPTION
    Checks file names and contents for
      - the extensions .rpt and .conversion.json, and
      - the private deny-list of corpus identifiers in local/denylist.txt
        (one identifier per line, '#' starts a comment; whole-word, case-insensitive).
    The deny-list never leaves local/. Without it only the extension check runs.

    Default: tracked and untracked (not ignored) files in the working tree, as used by build.ps1.
    -Staged: the index, as used by the pre-commit hook.
    -MessageFile: only the commit message in this file, as used by the commit-msg hook.

    Runs in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [switch]$Staged,
    [string]$MessageFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$denyListPath = Join-Path $root 'local\denylist.txt'
$findings = New-Object System.Collections.Generic.List[string]

if ($MessageFile) {
    # The message as typed; lines starting with '#' are git's comments, and everything below the scissors line of
    # `git commit --verbose` is the diff, which the pre-commit hook has checked.
    if (-not (Test-Path -LiteralPath $denyListPath)) {
        Write-Warning "No deny-list at local\denylist.txt; the commit message was not checked."
        exit 0
    }
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($line in @(Get-Content -LiteralPath $MessageFile -Encoding UTF8)) {
        if ($line -match '^# -+ >8 -+') { break }
        if ($line -notmatch '^#') { $lines.Add($line) }
    }
    $message = $lines -join "`n"
    $messageTerms = @(Get-Content -LiteralPath $denyListPath -Encoding UTF8 |
        ForEach-Object { ($_ -replace '#.*$', '').Trim() } |
        Where-Object { $_ -ne '' })
    foreach ($term in $messageTerms) {
        if ($message -match ('(?i)(?<![A-Za-z0-9_])' + [regex]::Escape($term) + '(?![A-Za-z0-9_])')) { $findings.Add($term) }
    }
    if ($message -match '(?i)[^\s.*`"'']+\.(rpt|conversion\.json)\b') { $findings.Add("file name: $($Matches[0])") }
    if ($findings.Count -gt 0) {
        Write-Host "Corpus check FAILED (commit message): $($findings.Count) finding(s)" -ForegroundColor Red
        $findings | Select-Object -Unique | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        exit 1
    }
    exit 0
}

Push-Location $root
try {
    # --- File names -------------------------------------------------------------------------
    if ($Staged) {
        $files = @(git -c core.quotepath=off ls-files --cached)
    } else {
        $files = @(git -c core.quotepath=off ls-files --cached --others --exclude-standard)
    }
    if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed.' }

    foreach ($file in $files) {
        if ($file -match '(?i)\.(rpt|conversion\.json)$') {
            $findings.Add("forbidden extension: $file")
        }
    }

    # --- Deny-list --------------------------------------------------------------------------
    $terms = @()
    if (Test-Path -LiteralPath $denyListPath) {
        $terms = @(Get-Content -LiteralPath $denyListPath -Encoding UTF8 |
            ForEach-Object { ($_ -replace '#.*$', '').Trim() } |
            Where-Object { $_ -ne '' })
    } else {
        Write-Warning "No deny-list at local\denylist.txt; only the extension check ran."
    }

    if ($terms.Count -gt 0) {
        foreach ($term in $terms) {
            $pattern = '(?i)(?<![A-Za-z0-9_])' + [regex]::Escape($term) + '(?![A-Za-z0-9_])'
            foreach ($file in $files) {
                if ($file -match $pattern) { $findings.Add("deny-listed name in path: $file") }
            }
        }

        # git grep reads the patterns from a file, so the terms never appear on a command line.
        $patternFile = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllLines($patternFile, [string[]]$terms, (New-Object System.Text.UTF8Encoding($false)))
            $scope = if ($Staged) { '--cached' } else { '--untracked' }
            $hits = @(git -c core.quotepath=off grep $scope -I -n -i -w -F -f $patternFile)
            $grepExit = $LASTEXITCODE
            if ($grepExit -gt 1) { throw "git grep failed with exit code $grepExit." }
            foreach ($hit in $hits) { $findings.Add("deny-listed identifier: $hit") }
        } finally {
            Remove-Item -LiteralPath $patternFile -Force -ErrorAction SilentlyContinue
        }
    }
} finally {
    Pop-Location
}

if ($findings.Count -gt 0) {
    $where = if ($Staged) { 'staged files' } else { 'working tree' }
    Write-Host "Corpus check FAILED ($where): $($findings.Count) finding(s)" -ForegroundColor Red
    $findings | Select-Object -Unique | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    Write-Host 'Corpus material must stay in local/ (test plan section 10).' -ForegroundColor Red
    exit 1
}

Write-Host "Corpus check passed ($($files.Count) files, $($terms.Count) deny-list terms)."
exit 0
