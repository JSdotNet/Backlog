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

# Follows a Claude marketplace that was renamed, through the 'previousNames' of its entry in the list:
# in Claude's own folder and in each herdr account of this PC, a marketplace registered under an earlier
# name is replaced by the one the list names, and the plugins installed from it are installed again from
# the new name, switched off where they were. The copies the old name left behind are deleted.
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

$claudePath = Find-Claude
if (-not $claudePath) {
  Write-Error 'The Claude CLI was not found. Install Claude Code first; nothing was changed.'
  exit 1
}

$list = Read-Json $ConfigPath
$renamed = @(foreach ($marketplace in $list.claude.marketplaces) {
    foreach ($previous in $marketplace.previousNames) {
      # A name another marketplace carries now is that marketplace's.
      if ($previous -and $list.claude.marketplaces.name -notcontains $previous) {
        [pscustomobject]@{ Old = $previous; New = $marketplace.name; Source = $marketplace.source }
      }
    }
  })

$problems = @()
$followed = 0
foreach ($folder in @('') + @(Get-HerdrAccounts)) {
  $claudeFolder = if ($folder) { $folder } elseif ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
  $shown = if ($folder) { "herdr account $folder" } else { "Claude's own folder" }
  $known = @((Read-ClaudeList $folder @('plugin', 'marketplace', 'list', '--json')) | ForEach-Object { $_.name })
  $installed = @((Read-ClaudeList $folder @('plugin', 'list', '--json')) | Where-Object { $_.scope -eq 'user' })

  foreach ($rename in $renamed) {
    # The plugins still to bring over. A run that failed halfway left them in this file, since Claude
    # forgets a marketplace's plugins once the marketplace is removed.
    $pending = Join-Path $claudeFolder "plugins\renamed-$($rename.Old).json"
    $plugins = @($installed | Where-Object { $_.id -like "*@$($rename.Old)" })
    foreach ($plugin in (Read-Json $pending)) { if ($plugins.id -notcontains $plugin.id) { $plugins += $plugin } }
    if ($known -notcontains $rename.Old -and $plugins.Count -eq 0 -and -not (Test-Path -LiteralPath $pending)) { continue }

    $followed++
    Write-Host "$($shown): $($rename.Old) is now $($rename.New)."
    if ($Check) { continue }

    # Removing a marketplace uninstalls its plugins, so the new one has to be within reach first.
    if ($known -notcontains $rename.New) {
      if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Write-Error 'git is not on PATH. Install Git for Windows first; nothing was changed.' }
      & git ls-remote $rename.Source HEAD | Out-Null
      if ($LASTEXITCODE -ne 0) {
        $problems += "$($rename.Source) cannot be reached, so $($rename.Old) was left as it is in $shown"
        continue
      }
    }

    New-Item -ItemType Directory -Path (Split-Path -Path $pending -Parent) -Force | Out-Null
    [System.IO.File]::WriteAllText($pending, (ConvertTo-Json -InputObject @($plugins | Select-Object -Property id, enabled)))

    if ($known -contains $rename.Old -and -not (Invoke-Claude $folder @('plugin', 'marketplace', 'remove', $rename.Old))) {
      $problems += "marketplace $($rename.Old) was not removed from $shown"
      continue
    }

    if ($known -notcontains $rename.New) {
      if (-not (Invoke-Claude $folder @('plugin', 'marketplace', 'add', $rename.Source))) {
        $problems += "marketplace $($rename.New) was not added to $shown"
        continue
      }
      $known += $rename.New
    }

    $before = $problems.Count
    $left = @((Read-ClaudeList $folder @('plugin', 'list', '--json')) | Where-Object { $_.scope -eq 'user' })
    foreach ($plugin in $plugins) {
      $id = "$(($plugin.id -split '@')[0])@$($rename.New)"
      if ($left.id -contains $plugin.id -and -not (Invoke-Claude $folder @('plugin', 'uninstall', $plugin.id, '--scope', 'user'))) { $problems += "$($plugin.id) was not uninstalled from $shown" }
      # Claude refuses to switch off a plugin that is off, which an earlier run may have left it.
      $isOff = @($left | Where-Object { $_.id -eq $id -and $_.enabled -eq $false }).Count -gt 0
      if ($left.id -notcontains $id -and -not (Invoke-Claude $folder @('plugin', 'install', $id, '--scope', 'user'))) {
        $problems += "$id was not installed in $shown"
      } elseif ($plugin.enabled -eq $false -and -not $isOff -and -not (Invoke-Claude $folder @('plugin', 'disable', $id))) {
        $problems += "$id was not switched off in $shown"
      }
    }

    if ($problems.Count -eq $before) {
      if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending -Force }
    } else {
      $problems += "run this step again, or delete $pending to leave those plugins out"
    }

    $copies = Join-Path $claudeFolder "plugins\cache\$($rename.Old)"
    if (Test-Path -LiteralPath $copies) { Remove-Item -LiteralPath $copies -Recurse -Force -ErrorAction SilentlyContinue }
  }
}

if ($problems.Count -gt 0) {
  Write-Error "$($problems -join '; ')." -ErrorAction Continue
  exit 1
}

if ($Check -and $followed -gt 0) { exit 1 }

Write-Host $(if ($followed -gt 0) { 'Every renamed marketplace is followed.' } else { 'No marketplace is registered under an earlier name.' }) -ForegroundColor Green
exit 0
