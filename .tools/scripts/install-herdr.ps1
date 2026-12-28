param(
  [string]$DevDrive = 'D:',
  # The herdr-ide checkout to install the mods from; <DevDrive>\Repos\herdr-ide when left out.
  # Cloned when it is not there yet.
  [string]$HerdrRoot,
  [string]$Repository = 'https://github.com/JSdotNet/herdr-ide.git'
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell can hang on its first JSON call, where System.Web starts its performance counters;
# with webengine4.dll loaded first it does not.
# Each script holds this itself, because the Dev PCs app copies them one by one.
if ($PSVersionTable.PSVersion.Major -lt 6) {
  Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
  [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
}

# Installs or updates herdr in one run: the desktop app and herdr-core (hc), the mods and
# layouts JSdotNet/herdr-ide pins in plugins/herdr-ide/mods.lock.json, the herdr worktree folder and
# the backlog layout. Run it again after every fix; a second run changes nothing new.
# Needs no elevation: both herdr installers write under %LOCALAPPDATA%\Programs.
# A setup step of the Dev PCs app: asks nothing and ends with exit 0 (done) or 1 (failed).
# The mods come from a herdr-ide checkout, not from the installed herdr-ide plugin: on a new PC no
# herdr account has that plugin yet. A checkout that is already there may hold work of yours, so it
# is never pulled or reset here: pull it yourself to install newer mods.
#
# mods.lock.json is a JSON list. Each entry:
#   { "kind": "mod" | "layout" | "file", "name": "<installed name>",
#     "source": "github:<owner>/<repo>", "path": "<folder or file in that repo>", "commit": "<sha>" }
#   { "kind": "mod" | "layout" | "file", "name": "<installed name>", "source": "local:<path under plugins/herdr-ide/>" }
# A mod is a folder installed as mods/<name>/; a layout is a .json file installed as layouts/<name>.json;
# a file (the start-claude.ps1 launcher) is installed as bin/<name>.

Write-Host 'Installing or updating herdr...'
Write-Host ''

function Test-CommandAvailable {
  param([string]$CommandName)
  return [bool](Get-Command $CommandName -ErrorAction SilentlyContinue)
}

function Update-SessionPath {
  # The herdr installers add their folders to the user PATH in the registry only.
  $machinePath = [Environment]::GetEnvironmentVariable('Path', 'Machine')
  $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
  $env:Path = "$machinePath;$userPath"
}

function Invoke-RemoteInstaller {
  param([string]$Url)
  Write-Host "Running $Url"
  $progressPreference = 'SilentlyContinue'
  Invoke-Expression (Invoke-RestMethod -Uri $Url)
  $progressPreference = 'Continue'
  Update-SessionPath
}

function Get-HerdrAppHome {
  if ($env:HERDR_APP_HOME) { return $env:HERDR_APP_HOME }
  return (Join-Path $HOME '.config\herdr-app')
}

function Read-ModLock {
  param([string]$LockPath)

  $raw = Get-Content -Path $LockPath -Raw
  if ([string]::IsNullOrWhiteSpace($raw)) { return @() }
  # The app runs this script in Windows PowerShell 5.1, whose ConvertFrom-Json has no -NoEnumerate
  # and keeps a list whole; PowerShell 7 needs the switch to keep a one-entry list a list.
  $parsed = if ($PSVersionTable.PSVersion.Major -ge 7) { ConvertFrom-Json -InputObject $raw -NoEnumerate } else { ConvertFrom-Json -InputObject $raw }
  if ($parsed -isnot [System.Array]) {
    throw "mods.lock.json must be a JSON list: $LockPath"
  }
  $entries = @($parsed)

  $names = @{}
  foreach ($entry in $entries) {
    if ($entry.kind -notin @('mod', 'layout', 'file')) {
      throw "mods.lock.json: entry '$($entry.name)' has kind '$($entry.kind)'; expected 'mod', 'layout' or 'file'."
    }
    if ([string]::IsNullOrWhiteSpace($entry.name) -or $entry.name -notmatch '^[A-Za-z0-9._-]+$') {
      throw "mods.lock.json: entry name '$($entry.name)' must be a plain folder or file name."
    }
    $key = "$($entry.kind):$($entry.name)"
    if ($names.ContainsKey($key)) { throw "mods.lock.json: $($entry.kind) '$($entry.name)' is listed twice." }
    $names[$key] = $true
    if ($entry.source -like 'github:*') {
      if ($entry.source -notmatch '^github:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$') {
        throw "mods.lock.json: '$($entry.name)' source '$($entry.source)' must read github:<owner>/<repo>."
      }
      if ($entry.commit -notmatch '^[0-9a-f]{40}$') {
        throw "mods.lock.json: '$($entry.name)' needs a full 40-character commit to pin '$($entry.source)'."
      }
      if ([string]::IsNullOrWhiteSpace($entry.path)) {
        throw "mods.lock.json: '$($entry.name)' needs the path of the $($entry.kind) inside '$($entry.source)'."
      }
    } elseif ($entry.source -notlike 'local:*') {
      throw "mods.lock.json: '$($entry.name)' source '$($entry.source)' must start with github: or local:."
    }
  }
  return $entries
}

function Get-GitHubSource {
  # Fetches one repository at one commit into the cache, once; a commit never changes.
  param(
    [string]$Repository,
    [string]$Commit,
    [string]$CacheRoot
  )

  $target = Join-Path $CacheRoot (Join-Path ($Repository -replace '/', '_') $Commit)
  if (Test-Path -Path (Join-Path $target '.herdr-install-complete') -PathType Leaf) {
    return $target
  }
  if (Test-Path -Path $target) { Remove-Item -Path $target -Recurse -Force }
  New-Item -ItemType Directory -Path $target -Force | Out-Null

  Write-Host "Fetching $Repository at $Commit"
  & git -C $target init --quiet
  & git -C $target fetch --quiet --depth 1 "https://github.com/$Repository.git" $Commit
  if ($LASTEXITCODE -ne 0) { throw "Could not fetch $Repository at $Commit." }
  & git -C $target -c advice.detachedHead=false checkout --quiet FETCH_HEAD
  if ($LASTEXITCODE -ne 0) { throw "Could not check out $Repository at $Commit." }
  New-Item -ItemType File -Path (Join-Path $target '.herdr-install-complete') -Force | Out-Null
  return $target
}

function Resolve-LockSource {
  param(
    $Entry,
    [string]$PluginRoot,
    [string]$CacheRoot
  )

  if ($Entry.source -like 'github:*') {
    $repository = $Entry.source.Substring('github:'.Length)
    $checkout = Get-GitHubSource -Repository $repository -Commit $Entry.commit -CacheRoot $CacheRoot
    $sourcePath = Join-Path $checkout $Entry.path
  } else {
    $sourcePath = Join-Path $PluginRoot $Entry.source.Substring('local:'.Length)
  }

  $fullPath = [System.IO.Path]::GetFullPath($sourcePath)
  if ($Entry.kind -eq 'mod' -and -not (Test-Path -Path $fullPath -PathType Container)) {
    throw "Mod '$($Entry.name)': no folder at $fullPath ($($Entry.source))."
  }
  if ($Entry.kind -in @('layout', 'file') -and -not (Test-Path -Path $fullPath -PathType Leaf)) {
    throw "$($Entry.kind) '$($Entry.name)': no file at $fullPath ($($Entry.source))."
  }
  return $fullPath
}

function Install-LockEntry {
  # Replaces only the folder or file the entry names; every other mod and layout stays as it is.
  param(
    $Entry,
    [string]$SourcePath,
    [string]$AppHome
  )

  if ($Entry.kind -eq 'mod') {
    $target = Join-Path (Join-Path $AppHome 'mods') $Entry.name
    if (Test-Path -Path $target) { Remove-Item -Path $target -Recurse -Force }
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Copy-Item -Path (Join-Path $SourcePath '*') -Destination $target -Recurse -Force
    return $target
  }

  if ($Entry.kind -eq 'file') {
    $binFolder = Join-Path $AppHome 'bin'
    New-Item -ItemType Directory -Path $binFolder -Force | Out-Null
    $target = Join-Path $binFolder $Entry.name
    Copy-Item -Path $SourcePath -Destination $target -Force
    return $target
  }

  $layoutsFolder = Join-Path $AppHome 'layouts'
  New-Item -ItemType Directory -Path $layoutsFolder -Force | Out-Null
  $target = Join-Path $layoutsFolder "$($Entry.name).json"
  Copy-Item -Path $SourcePath -Destination $target -Force
  return $target
}

function Set-HerdrWorktreeDirectory {
  param(
    [string]$SettingsPath,
    [string]$Directory
  )

  $raw = Get-Content -Path $SettingsPath -Raw
  $settings = if ([string]::IsNullOrWhiteSpace($raw)) { [pscustomobject]@{} } else { $raw | ConvertFrom-Json }

  if (-not ($settings.PSObject.Properties.Name -contains 'worktrees') -or $null -eq $settings.worktrees) {
    $settings | Add-Member -NotePropertyName 'worktrees' -NotePropertyValue ([pscustomobject]@{}) -Force
  }
  if ($settings.worktrees.PSObject.Properties.Name -contains 'directory') {
    if ($settings.worktrees.directory -eq $Directory) { return $false }
    $settings.worktrees.directory = $Directory
  } else {
    $settings.worktrees | Add-Member -NotePropertyName 'directory' -NotePropertyValue $Directory
  }

  $json = $settings | ConvertTo-Json -Depth 20
  [System.IO.File]::WriteAllText($SettingsPath, $json, (New-Object System.Text.UTF8Encoding($false)))
  return $true
}

if (-not (Test-Path -Path "$DevDrive\")) {
  Write-Error "Dev Drive '$DevDrive' does not exist."
  exit 1
}

if ([string]::IsNullOrWhiteSpace($HerdrRoot)) { $HerdrRoot = "$DevDrive\Repos\herdr-ide" }
$HerdrRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($HerdrRoot)

Update-SessionPath
if (-not (Test-CommandAvailable -CommandName 'git')) {
  Write-Error 'git is not on PATH. Install Git for Windows, then run this script again.'
  exit 1
}

# An empty folder is cloned into, as git allows; anything else there is left as it is.
if (-not (Test-Path -Path $HerdrRoot) -or -not (Get-ChildItem -Path $HerdrRoot -Force | Select-Object -First 1)) {
  Write-Host "Cloning $Repository to $HerdrRoot..."
  & git clone --quiet $Repository $HerdrRoot
  if ($LASTEXITCODE -ne 0) {
    Write-Error "git clone failed with exit code $LASTEXITCODE."
    exit 1
  }
}
$pluginRoot = Join-Path $HerdrRoot 'plugins\herdr-ide'
$lockPath = Join-Path $pluginRoot 'mods.lock.json'
if (-not (Test-Path -Path $lockPath -PathType Leaf)) {
  Write-Error ("No herdr lock file at $lockPath. Move or update what is at $HerdrRoot, " +
    'or pass -HerdrRoot with a herdr-ide checkout.')
  exit 1
}

if (-not (Test-CommandAvailable -CommandName 'sh')) {
  Write-Error ("sh is not on PATH. herdr-core needs it on Windows for templates. Install Git for Windows and add " +
    "its 'usr\bin' folder (usually C:\Program Files\Git\usr\bin) to your user PATH, then run this script again.")
  exit 1
}

# Step 1: herdr desktop app, and herdr-core (hc) when the app installer did not bring it
Write-Host 'Step 1: herdr desktop app and herdr-core...'
try {
  Invoke-RemoteInstaller -Url 'https://releases.herdr.dev/app/install.ps1'
} catch {
  Write-Error "herdr desktop app install failed: $_"
  exit 1
}
if (-not (Test-CommandAvailable -CommandName 'herdr-app')) {
  Write-Error 'herdr-app is still not on PATH after its installer ran. Open a new PowerShell window and run this script again.'
  exit 1
}
if (-not (Test-CommandAvailable -CommandName 'hc')) {
  try {
    Invoke-RemoteInstaller -Url 'https://releases.herdr.dev/core/install.ps1'
  } catch {
    Write-Error "herdr-core install failed: $_"
    exit 1
  }
  if (-not (Test-CommandAvailable -CommandName 'hc')) {
    Write-Error 'hc is still not on PATH after the herdr-core installer ran. Open a new PowerShell window and run this script again.'
    exit 1
  }
}
Write-Host 'herdr-app and hc are installed and up to date.' -ForegroundColor Green
Write-Host ''

# Step 2: herdr-ide's lock file, with every GitHub source fetched at its pinned commit
Write-Host 'Step 2: mods.lock.json...'
$cacheRoot = Join-Path $env:LOCALAPPDATA 'herdr-install\cache'
$appHome = Get-HerdrAppHome
try {
  $lockEntries = @(Read-ModLock -LockPath $lockPath)
  $sources = @{}
  foreach ($entry in $lockEntries) {
    $sources["$($entry.kind):$($entry.name)"] = Resolve-LockSource -Entry $entry -PluginRoot $pluginRoot -CacheRoot $cacheRoot
  }
} catch {
  Write-Error $_
  exit 1
}
Write-Host "$($lockEntries.Count) pinned mod(s) and layout(s) in $lockPath" -ForegroundColor Green
Write-Host ''

# Step 3: copy each mod and layout the lock file names
Write-Host 'Step 3: mods and layouts...'
$installedMods = New-Object System.Collections.Generic.List[object]
foreach ($entry in $lockEntries) {
  $target = Install-LockEntry -Entry $entry -SourcePath $sources["$($entry.kind):$($entry.name)"] -AppHome $appHome
  if ($entry.kind -eq 'mod') { $installedMods.Add([pscustomobject]@{ Name = $entry.name; Folder = $target }) }
  Write-Host "Installed $($entry.kind) '$($entry.name)' to $target" -ForegroundColor Green
}
if ($lockEntries.Count -eq 0) { Write-Host 'Nothing pinned yet; skipped.' }
Write-Host ''

# Step 4: herdr-app check on every installed mod
Write-Host 'Step 4: herdr-app check...'
foreach ($mod in $installedMods) {
  $checkOutput = & herdr-app check $mod.Folder 2>&1 | Out-String
  if ($LASTEXITCODE -ne 0) {
    Write-Host $checkOutput
    Write-Error "herdr-app check failed for mod '$($mod.Name)' ($($mod.Folder))."
    exit 1
  }
  Write-Host "Mod '$($mod.Name)' passed its check." -ForegroundColor Green
}
if ($installedMods.Count -eq 0) { Write-Host 'No mods to check.' }
Write-Host ''

# Step 5: herdr worktree folder and worktrees.directory
Write-Host 'Step 5: herdr worktree folder...'
$herdrWorktreePath = "$DevDrive\worktrees\herdr"
if (-not (Test-Path -Path $herdrWorktreePath -PathType Container)) {
  New-Item -ItemType Directory -Path $herdrWorktreePath -Force | Out-Null
  Write-Host "Created: $herdrWorktreePath" -ForegroundColor Green
}
$settingsPath = Join-Path $appHome 'settings.json'
if (-not (Test-Path -Path $settingsPath -PathType Leaf)) {
  Write-Error ("herdr's settings file is not at $settingsPath. Open the herdr app once so it writes it, " +
    "then run this script again.")
  exit 1
}
$worktreeSetting = $herdrWorktreePath -replace '\\', '/'
if (Set-HerdrWorktreeDirectory -SettingsPath $settingsPath -Directory $worktreeSetting) {
  Write-Host "Set worktrees.directory to $worktreeSetting in $settingsPath" -ForegroundColor Green
} else {
  Write-Host "worktrees.directory is already $worktreeSetting" -ForegroundColor Green
}
Write-Host ''

# Step 6: show the backlog layout, when it is installed and the app is running
Write-Host 'Step 6: backlog layout...'
$backlogLayout = Join-Path $appHome 'layouts\backlog.json'
if (-not (Test-Path -Path $backlogLayout -PathType Leaf)) {
  Write-Host 'The backlog layout is not installed yet; skipped.'
} else {
  & herdr-app status *> $null
  if ($LASTEXITCODE -ne 0) {
    Write-Host 'herdr is not running; open it and choose the backlog layout, or run this script again.'
  } else {
    & herdr-app do layout.switch --name backlog
    if ($LASTEXITCODE -ne 0) {
      Write-Error 'herdr-app could not switch to the backlog layout.'
      exit 1
    }
    Write-Host 'Switched the window to the backlog layout.' -ForegroundColor Green
  }
}
Write-Host ''

Write-Host 'herdr is ready.' -ForegroundColor Green
Write-Host 'The herdr-ide and backlog-herdr Claude plugins come from .tools\scripts\update-herdrplugins.ps1.'
exit 0
