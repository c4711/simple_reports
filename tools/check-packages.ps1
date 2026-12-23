<#
.SYNOPSIS
    T-HOST-02 (test plan 4.7): no native binaries and no unexpected dependencies in any shipped package.

.DESCRIPTION
    Opens every .nupkg in the given folder and checks each file: no runtimes/ or native/ folders, no
    executables or native libraries, and every .dll a pure managed AnyCPU assembly (MSIL), so the
    packages load in the hosts' x86 and x64 processes (spec H9). A package may depend only on our own
    packages and the listed third-party ones (architecture section 2). Exit code 0 passed, 1 failed.
    Runs in Windows PowerShell 5.1 and PowerShell 7; called by build.ps1 after packing.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackageFolder
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Reads the PE headers directly (AssemblyName.ProcessorArchitecture is always None on .NET Core):
# AnyCPU = machine i386, a CLR header, IL only, neither 32-bit-required nor 32-bit-preferred.
function Get-PeKind([string]$Path) {
    $b = [System.IO.File]::ReadAllBytes($Path)
    if ($b.Length -lt 0x40 -or $b[0] -ne 0x4D -or $b[1] -ne 0x5A) { return 'not a PE file' }
    $pe = [BitConverter]::ToInt32($b, 0x3C)
    if ([BitConverter]::ToUInt32($b, $pe) -ne 0x00004550) { return 'not a PE file' }
    $machine = [BitConverter]::ToUInt16($b, $pe + 4)
    $sections = [BitConverter]::ToUInt16($b, $pe + 6)
    $optionalSize = [BitConverter]::ToUInt16($b, $pe + 20)
    $optional = $pe + 24
    $magic = [BitConverter]::ToUInt16($b, $optional)
    $directories = if ($magic -eq 0x20B) { $optional + 112 } else { $optional + 96 }
    $clrRva = [BitConverter]::ToUInt32($b, $directories + 14 * 8)
    if ($clrRva -eq 0) { return 'native' }
    $clr = -1
    $table = $optional + $optionalSize
    for ($i = 0; $i -lt $sections; $i++) {
        $s = $table + $i * 40
        $va = [BitConverter]::ToUInt32($b, $s + 12)
        $size = [BitConverter]::ToUInt32($b, $s + 16)
        $raw = [BitConverter]::ToUInt32($b, $s + 20)
        if ($clrRva -ge $va -and $clrRva -lt $va + $size) { $clr = [int]($clrRva - $va + $raw) }
    }
    if ($clr -lt 0) { return 'malformed' }
    $flags = [BitConverter]::ToUInt32($b, $clr + 16)
    if (($flags -band 1) -eq 0) { return 'mixed-mode' }
    if ($machine -ne 0x14C) { return ('machine 0x{0:X}' -f $machine) }
    if (($flags -band 0x2) -ne 0 -or ($flags -band 0x20000) -ne 0) { return 'x86 only' }
    return 'AnyCPU'
}

$allowed = @('.dll', '.xml', '.nuspec', '.psmdcp', '.rels', '.md', '.png', '.txt')
$allowedDependencies = @('Microsoft.Data.SqlClient', 'Microsoft.Bcl.Cryptography')
$failures = @()
$packages = @(Get-ChildItem $PackageFolder -Filter *.nupkg)
if ($packages.Count -eq 0) { throw "No packages in $PackageFolder." }

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('sr-pkgscan-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    foreach ($package in $packages) {
        $target = Join-Path $work $package.BaseName
        [System.IO.Compression.ZipFile]::ExtractToDirectory($package.FullName, $target)
        $dlls = 0
        foreach ($file in Get-ChildItem $target -Recurse -File) {
            $relative = $file.FullName.Substring($target.Length + 1).Replace('\', '/')
            if ($relative -eq '[Content_Types].xml') { continue }
            if ($relative -match '(^|/)(runtimes|native)/') { $failures += "$($package.Name): $relative is in a native folder"; continue }
            if ($allowed -notcontains $file.Extension.ToLowerInvariant()) { $failures += "$($package.Name): $relative is not an allowed file type"; continue }
            if ($file.Extension -ne '.dll') { continue }
            $dlls++
            $kind = Get-PeKind $file.FullName
            if ($kind -ne 'AnyCPU') { $failures += "$($package.Name): $relative is $kind, not a pure managed AnyCPU assembly" }
        }
        $nuspec = [xml](Get-Content (Get-ChildItem $target -Filter *.nuspec).FullName -Raw)
        foreach ($dependency in $nuspec.SelectNodes("//*[local-name()='dependency']")) {
            $id = $dependency.GetAttribute('id')
            if ($id -notlike 'SimpleReports.*' -and $allowedDependencies -notcontains $id) { $failures += "$($package.Name): depends on $id" }
        }
        if ($dlls -eq 0) { $failures += "$($package.Name): no assembly" }
        Write-Host "  $($package.Name): $dlls assemblies checked"
    }
} finally {
    Remove-Item -Recurse -Force $work
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "  FAIL $_" -ForegroundColor Red }
    exit 1
}
Write-Host 'Package scan passed: no native binaries, no unexpected dependencies (T-HOST-02).'
exit 0
