<#
.SYNOPSIS
    Rename the product: changes EngineName and rewrites C# namespaces and the solution file name.

.DESCRIPTION
    The product name lives in one MSBuild property (EngineName in Directory.Build.props).
    Package IDs and assembly names follow automatically; namespaces in .cs files are text, so
    this script rewrites "<OldName>." prefixes in namespace and using lines. Public API names
    (CrudPage, AddCrudEngine, /api/crud, ...) are name-neutral and don't change.

    Run with -WhatIf first to see what would change. Commit before running.

.EXAMPLE
    ./scripts/rename.ps1 -NewName AcmeCrud -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Z][A-Za-z0-9]*$')]
    [string] $NewName
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root  = Split-Path $PSScriptRoot -Parent
$props = Join-Path $root 'Directory.Build.props'

$propsText = Get-Content $props -Raw
$match = [regex]::Match($propsText, '<EngineName[^>]*>([^<]+)</EngineName>')
if (-not $match.Success) { throw "EngineName not found in $props" }
$oldName = $match.Groups[1].Value.Trim()
if ($oldName -eq $NewName) { Write-Host "Already named $NewName."; return }

Write-Host "Renaming $oldName -> $NewName"

# 1) The single source of truth.
if ($PSCmdlet.ShouldProcess($props, "EngineName $oldName -> $NewName")) {
    $updated = $propsText.Replace(">$oldName</EngineName>", ">$NewName</EngineName>")
    Set-Content $props $updated -NoNewline -Encoding utf8
}

# 2) Namespaces and usings in C# files (only "<OldName>." prefixes on namespace/using lines).
$pattern = '^(\s*(?:global\s+)?(?:namespace|using)\s+(?:static\s+)?)' + [regex]::Escape($oldName) + '\.'
Get-ChildItem $root -Recurse -File -Include *.cs, *.cshtml, *.razor |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj|artifacts)[\\/]' } |
    ForEach-Object {
        $text = Get-Content $_.FullName -Raw
        $new  = [regex]::Replace($text, $pattern, "`$1$NewName.", 'Multiline')
        if ($new -ne $text -and $PSCmdlet.ShouldProcess($_.FullName, 'rewrite namespaces')) {
            Set-Content $_.FullName $new -NoNewline -Encoding utf8
        }
    }

# 3) Solution file name.
$sln = Join-Path $root "$oldName.slnx"
if ((Test-Path $sln) -and $PSCmdlet.ShouldProcess($sln, "rename to $NewName.slnx")) {
    Rename-Item $sln "$NewName.slnx"
}

Write-Host "Done. Also update: docs, README, and the examples repo's"
Write-Host "nuget.config package source mapping pattern ($oldName.* -> $NewName.*)."
