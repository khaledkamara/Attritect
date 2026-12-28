<#
.SYNOPSIS
    Publishes the verified engine packages to a NuGet feed. A dry run unless -Push is given.

.DESCRIPTION
    Package IDs on nuget.org are permanent: publish only once the product name is final.
    - Refuses development and CI versions (-dev, -ci).
    - Verifies the packages first (verify-packages.ps1).
    - Reads the API key from the NUGET_API_KEY environment variable only (never a parameter, so it can't end up
      in shell history).
    - Pushes each .nupkg; nuget.org takes the matching .snupkg with it.

.EXAMPLE
    ./scripts/publish.ps1 -Version 0.1.0-preview.1            # dry run: shows what would be pushed
.EXAMPLE
    $env:NUGET_API_KEY = '...'; ./scripts/publish.ps1 -Version 0.1.0-preview.1 -Push
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Source = 'https://api.nuget.org/v3/index.json',
    [string] $Feed = (Join-Path $PSScriptRoot '../artifacts/packages'),
    [string] $EngineName = 'Attritect',
    [switch] $Push
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -match '-(dev|ci)') { throw "Version '$Version' is a development build; pack a release version first (./build.ps1 -Version 0.1.0-preview.1)." }

& (Join-Path $PSScriptRoot 'verify-packages.ps1') -Version $Version -Feed $Feed -EngineName $EngineName

$packages = 'Contracts', 'Abstractions', 'Core', 'EntityFrameworkCore', 'AspNetCore', 'Permissions', 'SignIn' |
    ForEach-Object { Join-Path $Feed "$EngineName.$_.$Version.nupkg" }

if (-not $Push) {
    Write-Host "==> Dry run. These would be pushed to $Source :" -ForegroundColor Yellow
    $packages | ForEach-Object { Write-Host "    $(Split-Path $_ -Leaf)" }
    Write-Host "    Run again with -Push (and NUGET_API_KEY set) to publish. Package IDs are permanent." -ForegroundColor Yellow
    return
}

if ([string]::IsNullOrWhiteSpace($env:NUGET_API_KEY)) { throw 'Set the NUGET_API_KEY environment variable first.' }
foreach ($package in $packages) {
    Write-Host "==> Pushing $(Split-Path $package -Leaf)" -ForegroundColor Cyan
    dotnet nuget push $package --source $Source --api-key $env:NUGET_API_KEY --skip-duplicate
    if ($LASTEXITCODE -ne 0) { throw "Push failed for $package." }
}
Write-Host "==> Published $($packages.Count) packages ($Version)." -ForegroundColor Green
