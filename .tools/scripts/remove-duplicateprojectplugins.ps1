param(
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

# Uninstalls the plugins a project installs a second time: each one installed for a project, or for you
# in one project, that is also installed and on for you everywhere, in Claude's own folder and in each
# herdr account of this PC. Claude takes the plugin out of that project's .claude\settings.json, or
# settings.local.json, so a project that keeps the file in Git shows a change.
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

# Claude uninstalls for the project in the current folder. A removed worktree leaves its record behind, so
# a folder that is gone is made for the uninstall and deleted again.
function Remove-ProjectPlugin {
  param([string]$Folder, $Entry)
  $made = $null
  for ($path = $Entry.projectPath; $path -and -not (Test-Path -LiteralPath $path); $path = Split-Path -Path $path -Parent) { $made = $path }
  if ($made) { New-Item -ItemType Directory -Path $Entry.projectPath -Force | Out-Null }

  Push-Location -LiteralPath $Entry.projectPath
  try {
    return Invoke-Claude $Folder @('plugin', 'uninstall', $Entry.id, '--scope', $Entry.scope)
  } finally {
    Pop-Location
    if ($made) { Remove-Item -LiteralPath $made -Recurse -Force -ErrorAction SilentlyContinue }
  }
}

$claudePath = Find-Claude
if (-not $claudePath) {
  Write-Error 'The Claude CLI was not found. Install Claude Code first; nothing was changed.'
  exit 1
}

$found = 0
$failed = @()
foreach ($folder in @('') + @(Get-HerdrAccounts)) {
  $entries = @(Read-ClaudeList $folder @('plugin', 'list', '--json'))
  $everywhere = @($entries | Where-Object { $_.scope -eq 'user' -and $_.enabled -ne $false } | ForEach-Object { $_.id })

  foreach ($entry in $entries) {
    if ($entry.scope -notin @('project', 'local') -or -not $entry.projectPath -or $everywhere -notcontains $entry.id) { continue }

    $found++
    Write-Host "$($entry.id) is installed a second time in $($entry.projectPath) ($($entry.scope))."
    if ($Check) { continue }

    $removed = try { Remove-ProjectPlugin $folder $entry } catch { Write-Host $_.Exception.Message; $false }
    if (-not $removed) { $failed += "$($entry.id) in $($entry.projectPath)" }
  }
}

if ($failed.Count -gt 0) {
  Write-Error "Not uninstalled: $($failed -join ', ')." -ErrorAction Continue
  exit 1
}

if ($Check -and $found -gt 0) { exit 1 }

Write-Host $(if ($found -gt 0) { "Uninstalled $found second install(s)." } else { 'No project installs a plugin a second time.' }) -ForegroundColor Green
exit 0
