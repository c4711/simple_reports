<#
.SYNOPSIS
    Prepares a T-CLI-05 agent loop run (tests/agent-loop/README.md): builds sr, creates a working folder outside the
    repository (%TEMP%\sr-agent-loop\<time>) with only sr in bin\ and the task as TASK.md, and prints the prompt for a
    new Claude session started in that folder.
#>
[CmdletBinding()]
param(
    [string]$Task = 'task-01-sales-by-region.md'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$taskFile = Join-Path $PSScriptRoot $Task
if (-not (Test-Path $taskFile)) { throw "Task not found: $taskFile" }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
# Outside the repository, so the session cannot find the sources, samples or docs by looking around.
$run = Join-Path ([System.IO.Path]::GetTempPath()) "sr-agent-loop\$stamp"
$bin = Join-Path $run 'bin'
New-Item -ItemType Directory -Path $bin -Force | Out-Null

& dotnet publish (Join-Path $root 'src\SimpleReports.Cli\SimpleReports.Cli.csproj') -c Release -o $bin --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Building sr failed.' }

# The working folder holds only bin\ (sr) and the task text, which the prompt repeats.
Copy-Item $taskFile (Join-Path $run 'TASK.md')

$prompt = @"
You are in an empty folder. A report engine called SimpleReports is installed as bin\sr.exe in this folder.
Do the task in TASK.md. Learn the report format only from the tool itself: sr --help, sr schema, sr functions,
and the diagnostics of sr validate and sr render (look at the pages with sr render --png --overlay).
Do not search the web or look for other files on this computer. Work until sr render renders the report
without errors, or until you have run sr validate and sr render 15 times in total. Then list every point
where the tool's documentation or messages left you guessing, and what would have helped.
"@

Write-Host "Run folder: $run"
Write-Host ''
Write-Host 'Start a new Claude Code session in the run folder and paste this prompt:'
Write-Host ''
Write-Host $prompt
