<#
.SYNOPSIS
    Checks the packed engine packages before anyone publishes them.

.DESCRIPTION
    For each expected package of -Version in the feed: the assembly and its XML docs, the README, MIT license
    metadata, a description, a symbols package; the analyzers inside Abstractions; no dependency on a Pro package.
    Fails (exit code 1) on the first problem list. build.ps1 runs it after packing.

.EXAMPLE
    ./scripts/verify-packages.ps1 -Version 0.1.0-preview.1
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Feed = (Join-Path $PSScriptRoot '../artifacts/packages'),
    [string] $EngineName = 'Attritect'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem

$roles = 'Contracts', 'Abstractions', 'Core', 'EntityFrameworkCore', 'AspNetCore', 'Permissions', 'SignIn'
$problems = [System.Collections.Generic.List[string]]::new()

foreach ($role in $roles) {
    $id = "$EngineName.$role"
    $path = Join-Path $Feed "$id.$Version.nupkg"
    if (-not (Test-Path $path)) { $problems.Add("$id : package missing ($path)"); continue }
    if (-not (Test-Path (Join-Path $Feed "$id.$Version.snupkg"))) { $problems.Add("$id : symbols package (.snupkg) missing") }

    $zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path $path))
    try {
        $names = $zip.Entries | ForEach-Object FullName
        foreach ($required in "lib/net10.0/$id.dll", "lib/net10.0/$id.xml", 'README.md', 'icon.png') {
            if ($names -notcontains $required) { $problems.Add("$id : missing $required") }
        }
        if ($role -eq 'Abstractions' -and $names -notcontains "analyzers/dotnet/cs/$EngineName.Analyzers.dll") {
            $problems.Add("$id : the analyzers/generator aren't inside the package")
        }
        if ($role -eq 'Abstractions' -and $names -notcontains "analyzers/dotnet/cs/$EngineName.Analyzers.CodeFixes.dll") {
            $problems.Add("$id : the analyzer quick fixes aren't inside the package")
        }

        $entry = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        $reader = [System.IO.StreamReader]::new($entry.Open())
        try { [xml] $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $meta = $nuspec.package.metadata
        if ($meta.version -ne $Version) { $problems.Add("$id : version is $($meta.version), expected $Version") }
        if (-not $meta.license -or $meta.license.'#text' -ne 'MIT') { $problems.Add("$id : license isn't MIT") }
        if ([string]::IsNullOrWhiteSpace($meta.description)) { $problems.Add("$id : no description") }
        if ($meta.readme -ne 'README.md') { $problems.Add("$id : README not declared") }
        $dependencies = @($nuspec.SelectNodes("//*[local-name()='dependency']") | ForEach-Object { $_.id })
        if ($dependencies | Where-Object { $_ -like "$EngineName.Pro*" }) { $problems.Add("$id : a free package depends on a Pro package") }
    }
    finally { $zip.Dispose() }
}

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    throw "Package verification failed ($($problems.Count) problem(s))."
}
Write-Host "==> Verified $($roles.Count) packages ($Version)." -ForegroundColor Green
