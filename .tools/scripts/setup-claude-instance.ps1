param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$InstanceName,

    # Where the instances' profiles and launchers are kept.
    [string]$Root = "D:\.claude-instances"
)

$ErrorActionPreference = "Stop"

#
# The starter program the updater keeps current: it always starts the
# newest app-* version, so every instance follows the main installation.
#

$ClaudeExe = Join-Path $env:LOCALAPPDATA "AnthropicClaude\claude.exe"

if (-not (Test-Path $ClaudeExe))
{
    throw "Could not find $ClaudeExe. Is Claude Desktop installed?"
}

$ProfilePath = Join-Path $Root "profiles\$InstanceName"

Write-Host "Claude  : $ClaudeExe"
Write-Host "Profile : $ProfilePath"

New-Item -ItemType Directory -Force -Path $Root | Out-Null
New-Item -ItemType Directory -Force -Path $ProfilePath | Out-Null

#
# Generate CMD launcher
#

$LauncherPath = Join-Path $Root "Launch-$InstanceName.cmd"

$LauncherContent = @"
@echo off

if not exist "$ProfilePath" (
    mkdir "$ProfilePath"
)

start "" "$ClaudeExe" --user-data-dir="$ProfilePath"
"@

Set-Content `
    -Path $LauncherPath `
    -Value $LauncherContent `
    -Encoding ASCII

#
# Desktop shortcut
#

$DesktopPath = [Environment]::GetFolderPath("Desktop")

$ShortcutPath = Join-Path `
    $DesktopPath `
    "Claude ($InstanceName).lnk"

$Shell = New-Object -ComObject WScript.Shell
$Shortcut = $Shell.CreateShortcut($ShortcutPath)

$Shortcut.TargetPath = $LauncherPath
$Shortcut.Arguments = ""
$Shortcut.WorkingDirectory = $Root
$Shortcut.IconLocation = $ClaudeExe

$Shortcut.Save()

Write-Host ""
Write-Host "========================================"
Write-Host "Setup completed"
Write-Host "========================================"
Write-Host ""
Write-Host "Launcher:"
Write-Host "  $LauncherPath"
Write-Host ""
Write-Host "Shortcut:"
Write-Host "  $ShortcutPath"
Write-Host ""
Write-Host "An older copy under $Root\$InstanceName (if any) is no longer used and can be deleted."
