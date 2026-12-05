<#
.SYNOPSIS
  Packs ai/kit into docs/downloads/attritect-ai-kit.zip, the AI kit download on https://attritect.io/ai.

.DESCRIPTION
  Run it after changing anything in ai/kit and commit the zip with the change. With -Check it changes nothing and
  fails if the zip doesn't match ai/kit (CI runs it that way). Text is stored with LF line endings and a fixed
  timestamp, so the zip is the same on Windows and Linux.
#>
param([switch] $Check)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$kit = Join-Path $root 'ai/kit'
$zipPath = Join-Path $root 'docs/downloads/attritect-ai-kit.zip'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Get-KitFiles {
    $kitFull = (Resolve-Path $kit).Path
    Get-ChildItem $kitFull -Recurse -File -Force | ForEach-Object {
        [pscustomobject]@{
            Path = $_.FullName.Substring($kitFull.Length + 1).Replace('\', '/')
            Text = [IO.File]::ReadAllText($_.FullName).Replace("`r`n", "`n")
        }
    } | Sort-Object Path
}

$files = @(Get-KitFiles)

if ($Check) {
    if (-not (Test-Path $zipPath)) { throw "Missing $zipPath. Run scripts/pack-ai-kit.ps1 and commit the zip." }
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $inZip = @{}
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName.EndsWith('/')) { continue }
            $reader = New-Object IO.StreamReader($entry.Open(), $utf8)
            try { $inZip[$entry.FullName] = $reader.ReadToEnd() } finally { $reader.Dispose() }
        }
    } finally { $zip.Dispose() }

    $problems = @()
    foreach ($f in $files) {
        if (-not $inZip.ContainsKey($f.Path)) { $problems += "not in the zip: $($f.Path)" }
        elseif ($inZip[$f.Path] -ne $f.Text) { $problems += "changed: $($f.Path)" }
    }
    foreach ($name in $inZip.Keys) {
        if (-not ($files | Where-Object Path -eq $name)) { $problems += "only in the zip: $name" }
    }
    if ($problems.Count -gt 0) {
        $problems | ForEach-Object { Write-Host "  $_" }
        throw "docs/downloads/attritect-ai-kit.zip is out of date. Run scripts/pack-ai-kit.ps1 and commit the zip."
    }
    Write-Host "AI kit zip matches ai/kit ($($files.Count) files)."
    return
}

New-Item -ItemType Directory -Force (Split-Path $zipPath) | Out-Null
if (Test-Path $zipPath) { Remove-Item $zipPath }
$stamp = [DateTimeOffset]::new(2026, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
$zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in $files) {
        $entry = $zip.CreateEntry($f.Path, [IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime = $stamp
        $writer = New-Object IO.StreamWriter($entry.Open(), $utf8)
        try { $writer.Write($f.Text) } finally { $writer.Dispose() }
    }
} finally { $zip.Dispose() }
Write-Host "Packed $($files.Count) files into $zipPath"
