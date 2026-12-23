param(
  [string]$ConfigPath = (Join-Path $PSScriptRoot '..\ai-tools.json'),
  # This PC's own choices, which name the herdr account folders: the file the Dev PCs app names when it
  # runs this script, else the installed app's.
  [string]$ThisPcPath = $(if ($env:DEVPCS_THIS_PC) { $env:DEVPCS_THIS_PC } else { Join-Path $env:LOCALAPPDATA 'DevPCs\this-pc.json' }),
  # Changes nothing: ends with exit 0 when there is nothing to do, else 1.
  [switch]$Check
)

$ErrorActionPreference = 'Stop'

# Adds the allow and deny rules the list's plugins bring ('claudePermissions') to Claude's settings.json:
# in Claude's own folder for a plugin on for Claude, and in each herdr account of this PC for one on for
# herdr, once the plugin is installed there. Rules already there stay in their order, no rule is ever
# taken out, and every other setting is kept as written.
# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). With -Check it is that row's check command and only reads.

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

# System.Text.Json keeps every other setting as written, and only PowerShell 7 has it; the app starts
# its steps in Windows PowerShell.
if ($PSVersionTable.PSVersion.Major -lt 7) {
  $pwsh = Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $pwsh) {
    Write-Error 'PowerShell 7 (pwsh) is not on PATH. Install it first; nothing was changed.'
    exit 1
  }

  $arguments = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-ConfigPath', $ConfigPath, '-ThisPcPath', $ThisPcPath)
  if ($Check) { $arguments += '-Check' }
  & $pwsh.Path @arguments
  exit $LASTEXITCODE
}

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

function Test-OnFor {
  param($Plugin, [string]$HostName, $Choices)
  if ($Plugin.hosts -and $Plugin.hosts -notcontains $HostName) { return $false }
  $choice = $Choices | Where-Object { $_.name -eq $Plugin.name -and $null -ne $_.enabled } | Select-Object -First 1
  $enabled = if ($choice) { $choice.enabled } else { $Plugin.enabled }
  if ($enabled -is [bool]) { return $enabled }
  return $enabled -contains $HostName
}

# Adds the missing rules to the settings file and answers them; with -Check the file stays as it is.
function Add-Rules {
  param([string]$Path, $Rules)
  $text = if (Test-Path -LiteralPath $Path -PathType Leaf) { [System.IO.File]::ReadAllText($Path) } else { '' }
  # Assigned directly: an if used as a value would hand over the object's settings one by one.
  $root = [System.Text.Json.Nodes.JsonObject]::new()
  if ($text.Trim()) { $root = [System.Text.Json.Nodes.JsonNode]::Parse($text) }
  if ($root -isnot [System.Text.Json.Nodes.JsonObject]) { throw "$Path is not a JSON object." }

  if ($null -eq $root['permissions']) { $root['permissions'] = [System.Text.Json.Nodes.JsonObject]::new() }
  $permissions = $root['permissions']
  if ($permissions -isnot [System.Text.Json.Nodes.JsonObject]) { throw "'permissions' in $Path is not a JSON object." }

  $added = @()
  foreach ($kind in @('allow', 'deny')) {
    $wanted = @($Rules.$kind | Where-Object { $_ })
    if ($wanted.Count -eq 0) { continue }
    if ($null -eq $permissions[$kind]) { $permissions[$kind] = [System.Text.Json.Nodes.JsonArray]::new() }
    $present = $permissions[$kind]
    if ($present -isnot [System.Text.Json.Nodes.JsonArray]) { throw "'permissions.$kind' in $Path is not a JSON array." }

    $have = [System.Collections.Generic.HashSet[string]]::new([string[]]@($present | ForEach-Object { "$_" }))
    foreach ($rule in $wanted) {
      if ($have.Add($rule)) {
        $present.Add([System.Text.Json.Nodes.JsonValue]::Create([string]$rule))
        $added += "$kind $rule"
      }
    }
  }

  if ($added.Count -gt 0 -and -not $Check) {
    $options = [System.Text.Json.JsonSerializerOptions]::new()
    $options.WriteIndented = $true
    $options.Encoder = [System.Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
    $json = ($root.ToJsonString($options) -replace "`r`n", "`n") + "`n"
    if ($text.Contains("`r`n")) { $json = $json -replace "`n", "`r`n" }

    # herdr accounts may share one settings.json through a link: the file it leads to is replaced, never
    # the link. Written beside it and moved over, so a failed write leaves no half a file.
    $link = if (Test-Path -LiteralPath $Path) { (Get-Item -LiteralPath $Path -Force).ResolveLinkTarget($true) }
    $target = if ($link) { $link.FullName } else { $Path }
    [System.IO.File]::WriteAllText("$target.tmp", $json)
    [System.IO.File]::Move("$target.tmp", $target, $true)
  }

  return $added
}

$list = Read-Json $ConfigPath
$choices = (Read-Json $ThisPcPath).plugins
$own = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
$folders = @([pscustomobject]@{ Path = $own; Host = 'claude' }) + @(Get-HerdrAccounts | ForEach-Object { [pscustomobject]@{ Path = $_; Host = 'herdr' } })

$outstanding = 0
$failed = $false
$waiting = $false
foreach ($folder in $folders) {
  $installed = (Read-Json (Join-Path $folder.Path 'plugins\installed_plugins.json')).plugins

  foreach ($plugin in ($list.plugins | Where-Object { $_.claudePermissions })) {
    if (-not (Test-OnFor $plugin $folder.Host $choices)) { continue }

    $name = if ($plugin.claudeName) { $plugin.claudeName } else { $plugin.name }
    $marketplace = if ($plugin.claudeMarketplace) { $plugin.claudeMarketplace } else { @($list.claude.marketplaces)[0].name }
    $id = "$name@$marketplace"
    if (@($installed.$id).scope -notcontains 'user') {
      Write-Host "$id is not installed in $($folder.Path) yet, so its rules were not added. Install it, then run this step again."
      $waiting = $true
      continue
    }

    $settings = Join-Path $folder.Path 'settings.json'
    try {
      $added = @(Add-Rules $settings $plugin.claudePermissions)
    } catch {
      Write-Error $_.Exception.Message -ErrorAction Continue
      $failed = $true
      continue
    }

    $outstanding += $added.Count
    if ($added.Count -eq 0) { Write-Host "$($settings) has every rule of $id." }
    foreach ($rule in $added) { Write-Host "$(if ($Check) { 'Missing from' } else { 'Added to' }) $($settings): $rule" }
  }
}

if ($failed -or $waiting -or ($Check -and $outstanding -gt 0)) { exit 1 }
exit 0
