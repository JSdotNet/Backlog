param(
  [string]$ConfigPath = (Join-Path $PSScriptRoot '..\ai-tools.json'),
  # This PC's own choices, which name the herdr account folders: the file the Dev PCs app names when it
  # runs this script, else the installed app's.
  [string]$ThisPcPath = $(if ($env:DEVPCS_THIS_PC) { $env:DEVPCS_THIS_PC } else { Join-Path $env:LOCALAPPDATA 'DevPCs\this-pc.json' }),
  # The Claude CLI; found on PATH, else in Claude Desktop's folder, when left out.
  [string]$Claude,
  # Changes nothing: ends with exit 0 when there is nothing to do, else 1.
  [switch]$Check
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell can hang on its first JSON call, where System.Web starts its performance counters;
# with webengine4.dll loaded first it does not.
# Each script holds this itself, because the Dev PCs app copies them one by one.
if ($PSVersionTable.PSVersion.Major -lt 6) {
  Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
  [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
}

# Installs, updates, switches on and removes the list's plugins in each herdr account of this PC:
# a plugin on for herdr is installed, updated and switched on, one off for herdr is uninstalled, and
# a plugin the list does not name is left alone. This PC's own on and off choices go before the list's.
# Claude's own folder is not touched: the Dev PCs app's plugin rows look after that one.
# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). With -Check it is that row's check command and only reads.

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

# Claude prints its JSON as UTF-8, and a project path in it may hold any letter.
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

function Read-Json {
  param([string]$Path)
  if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return }
  $value = [System.IO.File]::ReadAllText($Path) | ConvertFrom-Json
  return $value
}

# The herdr account folders this PC names. One that does not exist is skipped, never made: a
# Claude folder made by accident would be a second Claude without a login.
function Get-HerdrAccounts {
  foreach ($account in (Read-Json $ThisPcPath).herdr.accounts) {
    $folder = [Environment]::ExpandEnvironmentVariables(([string]$account).Trim())
    if (-not $folder) { continue }
    if (Test-Path -LiteralPath $folder -PathType Container) { $folder } else { Write-Host "herdr account folder '$folder' does not exist; skipped." }
  }
}

function Find-Claude {
  if ($Claude) { return $Claude }
  foreach ($name in @('claude.cmd', 'claude.exe', 'claude')) {
    $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Path }
  }

  # Claude Desktop brings the CLI without putting it on PATH.
  Get-ChildItem -Path (Join-Path $env:APPDATA 'Claude\claude-code\*\claude.exe') -ErrorAction SilentlyContinue |
    Sort-Object -Property { try { [version]$_.Directory.Name } catch { [version]'0.0' } } -Descending |
    Select-Object -First 1 -ExpandProperty FullName
}

# Runs Claude under one config folder; an empty folder is the one Claude uses by itself.
function Invoke-WithClaude {
  param([string]$Folder, [string[]]$Arguments)
  $previous = $env:CLAUDE_CONFIG_DIR
  if ($Folder) { $env:CLAUDE_CONFIG_DIR = $Folder }
  try { & $claudePath @Arguments } finally { $env:CLAUDE_CONFIG_DIR = $previous }
}

function Invoke-Claude {
  param([string]$Folder, [string[]]$Arguments)
  Write-Host "> claude $($Arguments -join ' ')"
  Invoke-WithClaude $Folder $Arguments | Out-Host
  return $LASTEXITCODE -eq 0
}

function Read-ClaudeList {
  param([string]$Folder, [string[]]$Arguments)
  $text = (Invoke-WithClaude $Folder $Arguments | Out-String).Trim()
  if ($LASTEXITCODE -ne 0) { throw "claude $($Arguments -join ' ') failed with exit code $LASTEXITCODE." }
  if (-not $text) { return }
  # Through a variable: Windows PowerShell hands a JSON array on as one item otherwise.
  $entries = $text | ConvertFrom-Json
  return $entries
}

# On, off or $null when the row is not for herdr. A row without 'hosts' is for every host.
function Get-HerdrState {
  param($Plugin, $Choices)
  if ($Plugin.kind -in @('repository-skills', 'repository-canvases')) { return $null }
  if ($Plugin.hosts -and $Plugin.hosts -notcontains 'herdr') { return $null }
  $choice = $Choices | Where-Object { $_.name -eq $Plugin.name -and $null -ne $_.enabled } | Select-Object -First 1
  $enabled = if ($choice) { $choice.enabled } else { $Plugin.enabled }
  if ($enabled -is [bool]) { return $enabled }
  return $enabled -contains 'herdr'
}

# 'plugin update' keeps the copy it has when the version number did not change, so the copy is moved
# aside first and Claude makes it anew. The move fails while a program uses the copy; it then stays whole.
function Update-Plugin {
  param([string]$Folder, [string]$Id, [string]$Copy)
  $aside = $null
  if ($Copy -like '*\plugins\cache\*' -and (Test-Path -LiteralPath $Copy -PathType Container)) {
    $name = "$(Split-Path -Path $Copy -Leaf).stale-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    try {
      Rename-Item -LiteralPath $Copy -NewName $name
      $aside = Join-Path (Split-Path -Path $Copy -Parent) $name
    } catch {
      Write-Warning "A program uses the copy of $Id, so it is only renewed when its version changed."
    }
  }

  $updated = Invoke-Claude $Folder @('plugin', 'update', $Id)
  if ($aside) {
    if ($updated) {
      Remove-Item -LiteralPath $aside -Recurse -Force -ErrorAction SilentlyContinue
    } else {
      # A failed update may leave half a copy; the whole one goes back in its place.
      if (Test-Path -LiteralPath $Copy) { Remove-Item -LiteralPath $Copy -Recurse -Force }
      Rename-Item -LiteralPath $aside -NewName (Split-Path -Path $Copy -Leaf)
    }
  }

  return $updated
}

$accounts = @(Get-HerdrAccounts)
if ($accounts.Count -eq 0) {
  Write-Host 'This PC names no herdr account folder in Dev PCs'' Settings; nothing to do.' -ForegroundColor Green
  exit 0
}

$claudePath = Find-Claude
if (-not $claudePath) {
  Write-Error 'The Claude CLI was not found. Install Claude Code first; nothing was changed.'
  exit 1
}

$list = Read-Json $ConfigPath
$marketplaces = @($list.claude.marketplaces)
$choices = (Read-Json $ThisPcPath).plugins

$plugins = @(foreach ($plugin in $list.plugins) {
    $on = Get-HerdrState $plugin $choices
    if ($null -eq $on) { continue }
    $name = if ($plugin.claudeName) { $plugin.claudeName } else { $plugin.name }
    $marketplace = if ($plugin.claudeMarketplace) { $plugin.claudeMarketplace } else { $marketplaces[0].name }
    [pscustomobject]@{ Id = "$name@$marketplace"; Marketplace = $marketplace; On = $on }
  })

$problems = @()
foreach ($account in $accounts) {
  Write-Host "herdr account $account"
  $installed = @{}
  foreach ($entry in (Read-ClaudeList $account @('plugin', 'list', '--json'))) {
    if ($entry.scope -eq 'user') { $installed[$entry.id] = $entry }
  }

  if ($Check) {
    foreach ($plugin in $plugins) {
      $entry = $installed[$plugin.Id]
      if ($plugin.On -and (-not $entry -or $entry.enabled -eq $false)) { $problems += "$($plugin.Id) is not on in $account" }
      if (-not $plugin.On -and $entry) { $problems += "$($plugin.Id) is still installed in $account" }
    }
    continue
  }

  $known = @((Read-ClaudeList $account @('plugin', 'marketplace', 'list', '--json')) | ForEach-Object { $_.name })
  $failedMarketplaces = @()
  foreach ($marketplace in $marketplaces) {
    $arguments = if ($known -contains $marketplace.name) { @('plugin', 'marketplace', 'update', $marketplace.name) } else { @('plugin', 'marketplace', 'add', $marketplace.source) }
    if (-not (Invoke-Claude $account $arguments)) {
      $failedMarketplaces += $marketplace.name
      $problems += "marketplace $($marketplace.name) in $account"
    }
  }

  foreach ($plugin in $plugins) {
    $entry = $installed[$plugin.Id]
    $done = $true
    if (-not $plugin.On) {
      if ($entry) { $done = Invoke-Claude $account @('plugin', 'uninstall', $plugin.Id, '--scope', 'user') }
    } elseif ($failedMarketplaces -contains $plugin.Marketplace) {
      Write-Host "$($plugin.Id) skipped: its marketplace could not be refreshed."
    } elseif (-not $entry) {
      $done = Invoke-Claude $account @('plugin', 'install', $plugin.Id, '--scope', 'user')
    } else {
      $done = Update-Plugin $account $plugin.Id ([string]$entry.installPath)
      if ($done -and $entry.enabled -eq $false) { $done = Invoke-Claude $account @('plugin', 'enable', $plugin.Id) }
    }

    if (-not $done) { $problems += "$($plugin.Id) in $account" }
  }
}

if ($problems.Count -gt 0) {
  if ($Check) { Write-Host ($problems -join [Environment]::NewLine) } else { Write-Error "Failed: $($problems -join ', ')." -ErrorAction Continue }
  exit 1
}

Write-Host "The list's plugins are in place in $($accounts.Count) herdr account(s)." -ForegroundColor Green
exit 0
