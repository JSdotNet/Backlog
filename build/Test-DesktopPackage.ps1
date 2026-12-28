<#
.SYNOPSIS
    Fails when a build of Backlog desktop lacks a web file its pop-out pages need.

.DESCRIPTION
    The installed app serves its pop-out pages from the wwwroot folder beside the
    executable (local ADR 0098 section 10). Without blazor.web.js such a page still
    renders, but it never starts its circuit, so an edit made in it is lost. Nothing
    else in the build or at startup reports the missing file.

.PARAMETER Path
    The built .msix, or the folder that holds the head's build output.

.EXAMPLE
    ./build/Test-DesktopPackage.ps1 -Path ./out/Backlog.Desktop_1.2.3.0_x64.msix

.EXAMPLE
    ./build/Test-DesktopPackage.ps1 -Path src/App/Backlog.Desktop/bin/Release/net11.0-windows10.0.26100.0/win-x64
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$required = 'wwwroot/_framework/blazor.web.js'

if (-not (Test-Path -LiteralPath $Path)) {
    throw "Desktop build not found: $Path"
}

$fullPath = (Resolve-Path -LiteralPath $Path).ProviderPath
$length = $null

if (Test-Path -LiteralPath $fullPath -PathType Container) {
    $file = Join-Path $fullPath $required
    if (Test-Path -LiteralPath $file -PathType Leaf) {
        $length = (Get-Item -LiteralPath $file).Length
    }
}
else {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($fullPath)
    try {
        $entry = $zip.GetEntry($required)
        if ($entry) { $length = $entry.Length }
    }
    finally {
        $zip.Dispose()
    }
}

if ($null -eq $length) {
    throw "$required is missing from $fullPath"
}
if ($length -eq 0) {
    throw "$required is empty in $fullPath"
}

Write-Output "$required is present ($length bytes) in $fullPath"
