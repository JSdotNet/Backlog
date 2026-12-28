param(
  [string]$ConfigPath = (Join-Path $PSScriptRoot '..\ai-tools.json'),
  # This PC's own choices, which name the herdr account folders: the file the Dev PCs app names when it
  # runs this script, else the installed app's.
  [string]$ThisPcPath = $(if ($env:DEVPCS_THIS_PC) { $env:DEVPCS_THIS_PC } else { Join-Path $env:LOCALAPPDATA 'DevPCs\this-pc.json' }),
  # The Claude CLI; found on PATH, else in Claude Desktop's folder, when left out.
  [string]$Claude,
  # Where a plugin's published manifest is read, as <this>/<owner>/<repository>/HEAD/<path>; or a folder.
  [string]$Manifests = 'https://raw.githubusercontent.com',
  # The GitHub CLI, asked for a manifest that address does not give, as in a private repository; found on
  # PATH when left out.
  [string]$Gh,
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
# A marketplace registered from another source than the list's is added again, with its plugins.
# The list's MCP servers that are on for herdr are registered in each account too, and again when the
# list has another command, arguments or URL. One that is off stays registered: it may be the person's own.
# So does one that differs and holds more than the list knows, such as an env; both are noted.
# The check compares each plugin's version with the one its source publishes; for a private repository that
# needs the GitHub CLI (gh), signed in. A version it cannot read is noted and does not fail the check.
# Claude's own folder is not touched: the Dev PCs app's rows look after that one.
# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). With -Check it is that row's check command and only reads.

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

# Windows PowerShell may offer only TLS versions GitHub refuses.
if ($PSVersionTable.PSVersion.Major -lt 6) {
  [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
  Add-Type -AssemblyName System.Net.Http
}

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

# Whether this PC's choice is about the row: by the first property that names one, as the Dev PCs app has it.
function Test-SameRow {
  param($Choice, $Row)
  foreach ($property in @('packageId', 'name', 'command')) {
    if ($Choice.$property) { return $Choice.$property -eq $Row.$property }
  }
  return $false
}

# On, off or $null when the row is not for herdr. A row without 'hosts' is for every host.
function Get-HerdrState {
  param($Row, $Choices)
  if ($Row.kind -in @('repository-skills', 'repository-canvases')) { return $null }
  if ($Row.hosts -and $Row.hosts -notcontains 'herdr') { return $null }
  $choice = $Choices | Where-Object { $null -ne $_.enabled -and (Test-SameRow $_ $Row) } | Select-Object -First 1
  $enabled = if ($choice) { $choice.enabled } else { $Row.enabled }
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

function Get-InstalledPlugins {
  param([string]$Folder)
  $installed = @{}
  foreach ($entry in (Read-ClaudeList $Folder @('plugin', 'list', '--json'))) {
    if ($entry.scope -eq 'user') { $installed[$entry.id] = $entry }
  }
  return $installed
}

# Where Claude has a marketplace from: 'repo' for a GitHub shorthand, 'url' for a git URL, else nothing.
function Get-RegisteredSource {
  param($Known)
  if ($Known.repo) { return ([string]$Known.repo).Trim() }
  return ([string]$Known.url).Trim()
}

# Claude reports a source without the '#ref' it was added with.
function Get-ListedSource {
  param($Marketplace)
  return (([string]$Marketplace.source) -replace '#.*$').Trim()
}

# A shorthand and the URL of the same repository differ: Claude refreshes the one over SSH. A last '/' or
# '.git' makes no difference.
function Test-Moved {
  param($Known, $Marketplace)
  $registered = (Get-RegisteredSource $Known) -replace '/*(\.git)?/*$'
  $listed = (Get-ListedSource $Marketplace) -replace '/*(\.git)?/*$'
  return $registered -and $listed -and $registered -ne $listed
}

# The plugins still to bring back after a move. Claude forgets them once the marketplace is removed, so
# the file stays until all are back.
function Get-UnfinishedPath {
  param([string]$Folder, $Marketplace)
  return Join-Path $Folder "plugins\moved-$($Marketplace.name).json"
}

# Written beside its place and moved there, so a run that is stopped never leaves half a file.
function Write-Unfinished {
  param([string]$Path, $Plugins)
  New-Item -ItemType Directory -Path (Split-Path -Path $Path -Parent) -Force | Out-Null
  $new = "$Path.new"
  [System.IO.File]::WriteAllText($new, (ConvertTo-Json -InputObject @($Plugins | Select-Object -Property id, enabled)))
  if (Test-Path -LiteralPath $Path) { [System.IO.File]::Replace($new, $Path, [NullString]::Value) } else { [System.IO.File]::Move($new, $Path) }
}

# Claude would install a copy it still has of the same version, which is the old source's.
function Remove-OldCopies {
  param([string]$Folder, [string]$Marketplace)
  $copies = Join-Path $Folder "plugins\cache\$Marketplace"
  if (-not (Test-Path -LiteralPath $copies -PathType Container)) { return }
  $name = "$Marketplace.stale-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
  try {
    Rename-Item -LiteralPath $copies -NewName $name
    Remove-Item -LiteralPath (Join-Path (Split-Path -Path $copies -Parent) $name) -Recurse -Force -ErrorAction SilentlyContinue
  } catch {
    Write-Warning "A program uses the copies of $Marketplace, so its plugins may stay as they were until their version changes."
  }
}

function Test-Reachable {
  param([string]$Source)
  if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Host 'git is not on PATH. Install Git for Windows first.'
    return $false
  }
  # git reads a shorthand as a folder.
  if ($Source -match '^[\w-]+/[\w.-]+$') { $Source = "https://github.com/$Source.git" }
  & git ls-remote $Source HEAD | Out-Null
  return $LASTEXITCODE -eq 0
}

# Installs what a move took away and switches off again what was off; the plugins that did not come back.
function Restore-Plugins {
  param([string]$Folder, $Plugins)
  $installed = Get-InstalledPlugins $Folder
  foreach ($plugin in $Plugins) {
    $entry = $installed[$plugin.id]
    if (-not $entry -and -not (Invoke-Claude $Folder @('plugin', 'install', $plugin.id, '--scope', 'user'))) {
      $plugin.id
    } elseif ($plugin.enabled -eq $false -and $entry.enabled -ne $false -and -not (Invoke-Claude $Folder @('plugin', 'disable', $plugin.id))) {
      # Claude refuses to switch off a plugin that is off, which an earlier run may have left it.
      $plugin.id
    }
  }
}

# Where a plugin's manifest is published, as <owner>/<repository>/HEAD/<path>; nothing for a source
# that is not on GitHub.
function Get-ManifestPath {
  param([string]$Source)
  if ($Source.Trim() -notmatch '^(?:https://github\.com/)?([^/:]+)/([^/:]+?)(?:\.git)?(?::(.+?)|/(?:tree|blob)/[^/]+/(.+?))?/?$') { return }
  $folder = "$($Matches[3])$($Matches[4])".Trim('/')
  return (@($Matches[1], $Matches[2], 'HEAD', $folder, '.claude-plugin/plugin.json') | Where-Object { $_ }) -join '/'
}

# What an address gives; nothing when that takes too long. The limit is on the whole read: that of
# Invoke-WebRequest ends once the answer starts, and one that stops halfway is then waited for.
$web = New-Object System.Net.Http.HttpClient
$web.Timeout = [TimeSpan]::FromSeconds(5)
function Read-Address {
  param([string]$Address, [int]$Milliseconds)
  $reading = $web.GetStringAsync($Address)
  if ($reading.Wait($Milliseconds)) { return $reading.Result }
}

# A manifest as the signed-in GitHub CLI gives it; nothing when gh is not there, fails or takes too long.
# Started by hand: '&' has no time limit, and Windows PowerShell stops on what a program writes to stderr.
function Read-WithGh {
  param([string]$Path, [int]$Milliseconds)
  if (-not $ghPath -or $Milliseconds -le 0 -or $Path -notmatch '^[\w./-]+$') { return }
  $start = New-Object System.Diagnostics.ProcessStartInfo
  $start.FileName = $ghPath
  $start.Arguments = "api $($Path -replace '^([^/]+/[^/]+)/HEAD/', 'repos/$1/contents/') -H ""Accept: application/vnd.github.raw"""
  $start.UseShellExecute = $false
  $start.CreateNoWindow = $true
  $start.RedirectStandardInput = $true
  $start.RedirectStandardOutput = $true
  $start.RedirectStandardError = $true
  $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8
  $start.EnvironmentVariables['GH_PROMPT_DISABLED'] = '1'

  $process = [System.Diagnostics.Process]::Start($start)
  try {
    $process.StandardInput.Close()
    $output = $process.StandardOutput.ReadToEndAsync()
    # Read too, as a full pipe would hold gh up.
    $null = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($Milliseconds)) {
      # It would hang for the next plugin as well.
      $script:ghPath = $null
      & taskkill.exe /PID $process.Id /T /F *> $null
      return
    }
    if ($process.ExitCode -eq 0 -and $output.Wait(1000)) { return $output.Result }
  } finally {
    $process.Dispose()
  }
}

function Get-ManifestVersion {
  param([string]$Text)
  if ($Text) { return [string]($Text | ConvertFrom-Json).version }
}

# The version a plugin's source publishes, or nothing when it cannot be read: from the address anyone can
# read, else through gh, which can read a private repository. Each is read once. No read starts once all
# of them together took 20 seconds, as the app gives this whole check a minute.
$published = @{}
$publishedTime = New-Object System.Diagnostics.Stopwatch
function Get-PublishedVersion {
  param([string]$Source)
  $path = Get-ManifestPath $Source
  if (-not $path) { return }
  if (-not $published.ContainsKey($path)) {
    $published[$path] = $null
    if ($publishedTime.Elapsed.TotalSeconds -lt 20) {
      $publishedTime.Start()
      # Whatever goes wrong with either read, the check says that it cannot tell.
      try {
        $address = "$Manifests/$path"
        $text = if ($Manifests -match '^https?://') {
          Read-Address $address ([Math]::Min(5000, 20000 - $publishedTime.ElapsedMilliseconds))
        } else {
          [System.IO.File]::ReadAllText($address)
        }
        $published[$path] = Get-ManifestVersion $text
      } catch { }
      try {
        if (-not $published[$path]) {
          $left = 20000 - $publishedTime.ElapsedMilliseconds
          $published[$path] = Get-ManifestVersion (Read-WithGh $path ([Math]::Min(5000, $left)))
        }
      } catch { }
      $publishedTime.Stop()
    }
  }
  return $published[$path]
}

# Whether one dotted version is newer than another, a missing part being 0; nothing when either is not one.
function Test-Newer {
  param([string]$Version, [string]$Than)
  $dotted = '^\d{1,9}(\.\d{1,9}){0,3}$'
  if ($Version -notmatch $dotted -or $Than -notmatch $dotted) { return }
  $new = @("$Version.0.0.0".Split('.')[0..3] | ForEach-Object { [int]$_ })
  $old = @("$Than.0.0.0".Split('.')[0..3] | ForEach-Object { [int]$_ })
  return (New-Object version $new) -gt (New-Object version $old)
}

# The MCP servers registered in an account for every project, by name. Claude keeps them beside its
# sign-in, so no error may quote the file.
function Get-RegisteredServers {
  param([string]$Folder)
  $path = Join-Path $Folder '.claude.json'
  if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return @{} }
  try {
    $text = [System.IO.File]::ReadAllText($path)
    # The file names folders that may differ only in case, which a plain ConvertFrom-Json refuses.
    if ($PSVersionTable.PSVersion.Major -lt 6) {
      Add-Type -AssemblyName System.Web.Extensions
      $reader = New-Object System.Web.Script.Serialization.JavaScriptSerializer
      $reader.MaxJsonLength = [int]::MaxValue
      $reader.RecursionLimit = 1000
      $root = $reader.DeserializeObject($text)
    } else {
      $root = $text | ConvertFrom-Json -AsHashtable
    }
    $servers = $root['mcpServers']
  } catch {
    throw "$path cannot be read."
  }
  if ($null -eq $servers) { return @{} }
  return $servers
}

function Get-Arguments {
  param($Values)
  return @($Values | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { [string]$_ })
}

function Test-SameServer {
  param($Registered, $Server)
  if ($Server.Url) { return ([string]$Registered.url).TrimEnd('/') -eq $Server.Url.TrimEnd('/') }
  if ($Registered.url -or [string]$Registered.command -ne $Server.Command) { return $false }
  return (@(Get-Arguments $Registered.args) -join "`n") -ceq ($Server.Arguments -join "`n")
}

# What a registration holds that the list does not know, such as an env: adding it again would lose that.
function Get-OwnSettings {
  param($Registered)
  if ($Registered -isnot [System.Collections.IDictionary]) { return }
  foreach ($setting in $Registered.GetEnumerator()) {
    if ($setting.Key -in @('type', 'command', 'args', 'url')) { continue }
    if ($null -eq $setting.Value -or '' -eq $setting.Value) { continue }
    if ($setting.Value -is [System.Collections.ICollection] -and $setting.Value.Count -eq 0) { continue }
    $setting.Key
  }
}

function Register-Server {
  param([string]$Folder, $Registered, $Server)
  if ($Registered -and -not (Invoke-Claude $Folder @('mcp', 'remove', $Server.Name, '--scope', 'user'))) { return $false }
  if ($Server.Url) { return Invoke-Claude $Folder @('mcp', 'add', '--transport', 'http', '--scope', 'user', $Server.Name, $Server.Url) }
  return Invoke-Claude $Folder (@('mcp', 'add', '--scope', 'user', $Server.Name, '--', $Server.Command) + $Server.Arguments)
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

$ghPath = $Gh
if (-not $ghPath) {
  $ghPath = Get-Command gh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Path
}

$list = Read-Json $ConfigPath
$marketplaces = @($list.claude.marketplaces)
$thisPc = Read-Json $ThisPcPath

$plugins = @(foreach ($plugin in $list.plugins) {
    $on = Get-HerdrState $plugin $thisPc.plugins
    if ($null -eq $on) { continue }
    $name = if ($plugin.claudeName) { $plugin.claudeName } else { $plugin.name }
    $marketplace = if ($plugin.claudeMarketplace) { $plugin.claudeMarketplace } else { $marketplaces[0].name }
    [pscustomobject]@{ Id = "$name@$marketplace"; Marketplace = $marketplace; On = $on; Source = [string]$plugin.source }
  })

$servers = @(foreach ($server in $list.mcpServers) {
    $on = Get-HerdrState $server $thisPc.mcpServers
    if ($null -eq $on) { continue }
    $claudeRow = $server.claude
    $name = if ($claudeRow.name) { $claudeRow.name } else { $server.name }
    if ($on) {
      $left = if (-not $claudeRow) {
        'the list has no claude section for it'
      } elseif (-not $claudeRow.command -and -not $claudeRow.url) {
        'the list names no command or URL for it'
      } elseif ($claudeRow.headers -or $claudeRow.headersHelper -or "$($claudeRow.command) $($claudeRow.args) $($claudeRow.url)" -like '*${*') {
        'it needs headers or a value filled in, which this script does not do'
      } elseif ($claudePath -match '\.(cmd|bat)$' -and "$name $($claudeRow.command) $($claudeRow.args) $($claudeRow.url)" -match '[&|^%<>"]') {
        "the Claude CLI found is a command file, which cannot take one of & | ^ % < > "" in an argument or URL"
      }
      if ($left) {
        Write-Host "MCP server $name skipped: $left."
        continue
      }
    }
    $url = ''
    if ($claudeRow.type -eq 'http' -or -not $claudeRow.command) { $url = ([string]$claudeRow.url).Trim() }
    [pscustomobject]@{
      Name = $name
      On = $on
      Url = $url
      Command = [string]$claudeRow.command
      Arguments = @(Get-Arguments $claudeRow.args)
    }
  })

$problems = @()
foreach ($account in $accounts) {
  Write-Host "herdr account $account"
  $installed = Get-InstalledPlugins $account
  $registered = @(Read-ClaudeList $account @('plugin', 'marketplace', 'list', '--json'))

  if ($servers.Count -gt 0) {
    try { $registeredServers = Get-RegisteredServers $account } catch {
      $problems += [string]$_
      $registeredServers = $null
    }
    foreach ($server in $servers) {
      if ($null -eq $registeredServers) { break }
      $known = $registeredServers[$server.Name]
      if (-not $server.On) {
        if ($known) { Write-Host "MCP server $($server.Name) is off for herdr, and is left registered in $account." }
      } elseif ($known -and (Test-SameServer $known $server)) {
        continue
      } elseif ($own = @(Get-OwnSettings $known)) {
        Write-Host "MCP server $($server.Name) in $account differs from the list, and is left as it is because it also holds $($own -join ', ')."
      } elseif (-not $Check) {
        if (-not (Register-Server $account $known $server)) { $problems += "MCP server $($server.Name) in $account" }
      } elseif ($known) {
        $problems += "MCP server $($server.Name) in $account is registered otherwise than the list has it"
      } else {
        $problems += "MCP server $($server.Name) is not registered in $account"
      }
    }
  }

  if ($Check) {
    foreach ($marketplace in $marketplaces) {
      $known = $registered | Where-Object { $_.name -eq $marketplace.name } | Select-Object -First 1
      if (Test-Moved $known $marketplace) {
        $problems += "marketplace $($marketplace.name) in $account is registered from $(Get-RegisteredSource $known), the list has $(Get-ListedSource $marketplace)"
      } elseif (Test-Path -LiteralPath (Get-UnfinishedPath $account $marketplace)) {
        $problems += "marketplace $($marketplace.name) in $account moved, and not all its plugins are back"
      }
    }

    foreach ($plugin in $plugins) {
      $entry = $installed[$plugin.Id]
      if ($plugin.On -and (-not $entry -or $entry.enabled -eq $false)) { $problems += "$($plugin.Id) is not on in $account" }
      if (-not $plugin.On -and $entry) { $problems += "$($plugin.Id) is still installed in $account" }
      if ($plugin.On -and $entry) {
        $newest = Get-PublishedVersion $plugin.Source
        $newer = Test-Newer $newest ([string]$entry.version)
        if ($newer) { $problems += "$($plugin.Id) in $account is version $($entry.version), its source has $newest" }
        if ($null -eq $newer) { Write-Host "Cannot tell whether $($plugin.Id) is up to date in ${account}: its version there or at its source is not known." }
      }
    }
    continue
  }

  $failedMarketplaces = @()
  foreach ($marketplace in $marketplaces) {
    $known = $registered | Where-Object { $_.name -eq $marketplace.name } | Select-Object -First 1
    $unfinished = Get-UnfinishedPath $account $marketplace
    $moved = Test-Moved $known $marketplace

    if ($moved) {
      Write-Host "$($marketplace.name) is registered from $(Get-RegisteredSource $known), the list has $(Get-ListedSource $marketplace)."
      # Removing a marketplace uninstalls its plugins, so the new source has to be within reach first.
      if (-not (Test-Reachable (Get-ListedSource $marketplace))) {
        $failedMarketplaces += $marketplace.name
        $problems += "marketplace $($marketplace.name) in $account, left as it is because $($marketplace.source) cannot be reached"
        continue
      }

      # What an earlier run wrote down goes first: a plugin it brought back may still have to be switched off.
      $back = @(Read-Json $unfinished)
      foreach ($entry in ($installed.Values | Sort-Object -Property id)) {
        if ($entry.id -like "*@$($marketplace.name)" -and $back.id -notcontains $entry.id) { $back += $entry }
      }
      Write-Unfinished $unfinished $back
    }

    $done = -not $moved -or (Invoke-Claude $account @('plugin', 'marketplace', 'remove', $marketplace.name))
    if ($done) {
      if ($moved) { Remove-OldCopies $account $marketplace.name }
      $arguments = if ($known -and -not $moved) { @('plugin', 'marketplace', 'update', $marketplace.name) } else { @('plugin', 'marketplace', 'add', $marketplace.source) }
      $done = Invoke-Claude $account $arguments
    }
    if (-not $done) {
      $failedMarketplaces += $marketplace.name
      $problems += "marketplace $($marketplace.name) in $account"
      continue
    }

    if (Test-Path -LiteralPath $unfinished) {
      # The plugins the list decides on for herdr are left to the loop below.
      $left = @(Restore-Plugins $account @(@(Read-Json $unfinished) | Where-Object { $plugins.Id -notcontains $_.id }))
      foreach ($id in $left) { $problems += "$id in $account" }
      if ($left.Count -eq 0) {
        Remove-Item -LiteralPath $unfinished -Force
      } else {
        $problems += "run this step again, or delete $unfinished to leave those plugins out"
      }
    }
  }

  # A marketplace that moved took its plugins with it.
  $installed = Get-InstalledPlugins $account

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

Write-Host "The list's plugins and MCP servers are in place in $($accounts.Count) herdr account(s)." -ForegroundColor Green
exit 0
