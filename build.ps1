<#
.SYNOPSIS
    Restore, build, test and pack the engine into the local NuGet feed (artifacts/packages).

.DESCRIPTION
    The examples repo (ArchitectureEngine.Examples, a sibling folder) restores the engine packages
    from artifacts/packages. Because local builds reuse the same version (default 0.1.0-dev), this
    script also removes that version of the engine packages from the NuGet global cache, so the
    examples always pick up the freshly packed bits.

.EXAMPLE
    ./build.ps1
.EXAMPLE
    ./build.ps1 -Version 0.1.0-preview.1 -Configuration Release
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [string] $Version = '0.1.0-dev',
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root      = $PSScriptRoot
$solution  = (Get-ChildItem $root -Filter *.slnx | Select-Object -First 1).FullName   # name follows EngineName
if (-not $solution) { throw "No .slnx found in $root" }
$feed      = Join-Path $root 'artifacts/packages'

function Invoke-Step([string] $Title, [scriptblock] $Action) {
    Write-Host "==> $Title" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Title failed (exit code $LASTEXITCODE)." }
}

Invoke-Step 'Restore' { dotnet restore $solution }
Invoke-Step 'Build'   { dotnet build $solution -c $Configuration --no-restore -p:Version=$Version }

if (-not $SkipTests) {
    Invoke-Step 'Test' { dotnet test --solution $solution -c $Configuration --no-build }
}

New-Item -ItemType Directory -Force $feed | Out-Null
Invoke-Step 'Pack' { dotnet pack $solution -c $Configuration --no-build -p:Version=$Version -o $feed }

$engineNameForVerify = (dotnet msbuild (Join-Path $root 'src/Core/Core.csproj') -getProperty:EngineName).Trim()
& (Join-Path $root 'scripts/verify-packages.ps1') -Version $Version -Feed $feed -EngineName $engineNameForVerify

# Drop this version of our packages from the global cache so consumers restore the new build.
$engineName = (dotnet msbuild (Join-Path $root 'src/Core/Core.csproj') -getProperty:EngineName).Trim()
$cacheLine  = dotnet nuget locals global-packages --list
$cache      = ($cacheLine -replace '^global-packages:\s*', '').Trim()
if (Test-Path $cache) {
    Get-ChildItem $cache -Directory -Filter "$($engineName.ToLowerInvariant()).*" |
        ForEach-Object { Join-Path $_.FullName $Version.ToLowerInvariant() } |
        Where-Object { Test-Path $_ } |
        ForEach-Object { Remove-Item -Recurse -Force $_; Write-Host "    cleared cache: $_" }
}

Write-Host "==> Done. Packages ($Version) in $feed" -ForegroundColor Green
Get-ChildItem $feed -Filter "*.$Version.nupkg" | ForEach-Object { Write-Host "    $($_.Name)" }
