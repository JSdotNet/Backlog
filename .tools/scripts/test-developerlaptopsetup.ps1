param(
  [string]$DevDrive = 'D:',
  [string]$CacheRoot = 'D:\.cache',
  # The Backlog checkout to check: the one this script sits in, else <DevDrive>\Repos\Backlog.
  [string]$BacklogRoot,
  # The herdr-ide checkout whose mods are checked; <DevDrive>\Repos\herdr-ide when left out.
  [string]$HerdrRoot,
  # One step to check, by its row id in the tool list; every step when left out.
  [ValidateSet('dev-drive', 'wsl2-prerequisites', 'worktree-folders', 'package-caches-on-dev-drive', 'backlog-checkout', 'herdr', 'Docker.DockerDesktop', 'tools')]
  [string]$Step,
  [switch]$SkipDockerHelloWorld,
  [switch]$SkipContainerSmokeTest
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell can hang on its first JSON call, where System.Web starts its performance counters;
# with webengine4.dll loaded first it does not.
# Each script holds this itself, because the Dev PCs app copies them one by one.
if ($PSVersionTable.PSVersion.Major -lt 6) {
  Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
  [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
}

# Checks this PC. With -Step it checks one step of the tool list and is that row's check
# command in the Dev PCs app; without it, it checks every step and is the check at the end.
# Reads only, asks nothing, and ends with exit 0 (passed) or 1 (failed).

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

$issues = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Issue {
  param([string]$Message)
  $issues.Add($Message)
}

function Add-Warning {
  param([string]$Message)
  $warnings.Add($Message)
}

function Test-CommandAvailable {
  param([string]$CommandName)
  return [bool](Get-Command $CommandName -ErrorAction SilentlyContinue)
}

if ([string]::IsNullOrWhiteSpace($BacklogRoot)) {
  $ownCheckout = Join-Path $PSScriptRoot '..\..'
  $BacklogRoot = if (Test-Path -Path (Join-Path $ownCheckout 'plugins\backlog-herdr') -PathType Container) { $ownCheckout } else { "$DevDrive\Repos\Backlog" }
}

if ([string]::IsNullOrWhiteSpace($HerdrRoot)) { $HerdrRoot = "$DevDrive\Repos\herdr-ide" }

function Test-DevDrive {
  $devDriveRoot = "$DevDrive\"
  if (-not (Test-Path -Path $devDriveRoot)) {
    Add-Issue "Dev Drive '$DevDrive' does not exist."
  } else {
    try {
      $driveLetter = $DevDrive.TrimEnd(':')
      $volume = Get-Volume -DriveLetter $driveLetter -ErrorAction Stop
      if ($volume.FileSystem -ne 'ReFS') {
        Add-Warning "Drive '$DevDrive' is '$($volume.FileSystem)' instead of 'ReFS'. If this is intentional, continue."
      }
    } catch {
      Add-Warning "Could not determine file system type for '$DevDrive'."
    }
  }
}

function Test-Wsl2Prerequisites {
  if (-not (Test-CommandAvailable -CommandName 'wsl')) {
    Add-Issue 'wsl is not installed or not on PATH.'
    return
  }

  try {
    $null = & wsl.exe --status 2>&1
    $wslExit = $LASTEXITCODE
  } catch {
    $wslExit = 1
  }
  if ($wslExit -ne 0) {
    Add-Issue "wsl --status failed with exit code $wslExit. Run enable-wsl2prerequisites.ps1 and restart."
  }
}

function Test-WorktreeFolders {
  if (-not (Test-Path -Path "$DevDrive\worktrees\claude")) {
    Add-Issue "Missing directory: $DevDrive\worktrees\claude"
  }
}

function Test-PackageCaches {
  $cacheRootFullPath = [System.IO.Path]::GetFullPath($CacheRoot)
  $devDriveNormalized = $DevDrive.TrimEnd(':') + ':'
  if (-not $cacheRootFullPath.StartsWith($devDriveNormalized, [System.StringComparison]::OrdinalIgnoreCase)) {
    Add-Issue "Cache root '$CacheRoot' is not on dev drive '$DevDrive'."
  }

  $nugetPackagesExpected = Join-Path $CacheRoot 'nuget\packages'
  $nugetHttpCacheExpected = Join-Path $CacheRoot 'nuget\http-cache'
  $npmCacheExpected = Join-Path $CacheRoot 'npm'

  $requiredDirectories = @(
    $CacheRoot,
    (Join-Path $CacheRoot 'nuget'),
    $nugetPackagesExpected,
    $nugetHttpCacheExpected,
    $npmCacheExpected
  )

  foreach ($directory in $requiredDirectories) {
    if (-not (Test-Path -Path $directory)) {
      Add-Issue "Missing directory: $directory"
    }
  }

  $nugetPackagesActual = [Environment]::GetEnvironmentVariable('NUGET_PACKAGES', 'User')
  $nugetHttpCacheActual = [Environment]::GetEnvironmentVariable('NUGET_HTTP_CACHE_PATH', 'User')

  if ($nugetPackagesActual -ne $nugetPackagesExpected) {
    Add-Issue "NUGET_PACKAGES mismatch. Expected '$nugetPackagesExpected' but found '$nugetPackagesActual'."
  }

  if ($nugetHttpCacheActual -ne $nugetHttpCacheExpected) {
    Add-Issue "NUGET_HTTP_CACHE_PATH mismatch. Expected '$nugetHttpCacheExpected' but found '$nugetHttpCacheActual'."
  }

  if (Test-CommandAvailable -CommandName 'npm') {
    $npmCacheActual = (npm config get cache).Trim()
    if ($npmCacheActual -ne $npmCacheExpected) {
      Add-Issue "npm cache mismatch. Expected '$npmCacheExpected' but found '$npmCacheActual'."
    }
  } else {
    Add-Warning 'npm is not installed or not on PATH. npm cache check skipped.'
  }
}

function Test-BacklogCheckout {
  if (-not (Test-Path -Path (Join-Path $BacklogRoot 'plugins\backlog-herdr') -PathType Container)) {
    Add-Issue "No Backlog checkout at $BacklogRoot. Run new-backlogcheckout.ps1."
  }
}

function Test-Herdr {
  foreach ($command in @('herdr-app', 'hc')) {
    if (-not (Test-CommandAvailable -CommandName $command)) {
      Add-Issue "$command is not installed or not on PATH."
    }
  }

  if (-not (Test-Path -Path "$DevDrive\worktrees\herdr")) {
    Add-Issue "Missing directory: $DevDrive\worktrees\herdr"
  }

  if (Test-CommandAvailable -CommandName 'hc') {
    try {
      $hcList = hc ls 2>&1 | Out-String
      if ($LASTEXITCODE -ne 0) {
        Add-Issue "hc ls failed: $hcList"
      }
    } catch {
      Add-Issue 'hc ls failed.'
    }
  }

  # Everything herdr-ide pins for herdr is installed (install-herdr.ps1 copies them).
  $herdrLockPath = Join-Path $HerdrRoot 'plugins\herdr-ide\mods.lock.json'
  $herdrAppHome = if ($env:HERDR_APP_HOME) { $env:HERDR_APP_HOME } else { Join-Path $HOME '.config\herdr-app' }
  if (Test-Path -Path $herdrLockPath -PathType Leaf) {
    try {
      $herdrLockEntries = @(ConvertFrom-Json -InputObject (Get-Content -Path $herdrLockPath -Raw))
      if ($herdrLockEntries.Count -eq 1 -and $herdrLockEntries[0] -is [System.Array]) { $herdrLockEntries = @($herdrLockEntries[0]) }
      foreach ($entry in $herdrLockEntries) {
        if ($entry.kind -eq 'layout') {
          $installedPath = Join-Path $herdrAppHome "layouts\$($entry.name).json"
        } elseif ($entry.kind -eq 'file') {
          $installedPath = Join-Path $herdrAppHome "bin\$($entry.name)"
        } else {
          $installedPath = Join-Path $herdrAppHome "mods\$($entry.name)"
        }
        if (-not (Test-Path -Path $installedPath)) {
          Add-Issue "herdr $($entry.kind) '$($entry.name)' from mods.lock.json is not installed at $installedPath. Run install-herdr.ps1."
        }
      }
    } catch {
      Add-Issue "Could not read $herdrLockPath`: $_"
    }
  } else {
    Add-Issue "No herdr lock file at $herdrLockPath. Run install-herdr.ps1."
  }

  # herdr writes its settings file when it first opens; until then install-herdr.ps1 cannot point it here.
  $herdrSettingsPath = Join-Path $herdrAppHome 'settings.json'
  if (-not (Test-Path -Path $herdrSettingsPath -PathType Leaf)) {
    Add-Issue "herdr's settings file is not at $herdrSettingsPath. Open the herdr app once so it writes it, then run install-herdr.ps1."
    return
  }
  try {
    $worktreesActual = [string](Get-Content -Path $herdrSettingsPath -Raw | ConvertFrom-Json).worktrees.directory
  } catch {
    Add-Issue "Could not read $herdrSettingsPath."
    return
  }
  $worktreesExpected = "$DevDrive/worktrees/herdr" -replace '\\', '/'
  if (($worktreesActual -replace '\\', '/').TrimEnd('/') -ne $worktreesExpected) {
    Add-Issue "herdr's worktrees.directory mismatch. Expected '$worktreesExpected' but found '$worktreesActual'. Run install-herdr.ps1."
  }
}

function Test-Containers {
  if (Test-CommandAvailable -CommandName 'docker') {
    try {
      $dockerVersion = (docker --version).Trim()
      if ([string]::IsNullOrWhiteSpace($dockerVersion)) {
        Add-Issue 'docker is installed but version check returned no output.'
      }
    } catch {
      Add-Issue 'docker version check failed.'
    }

    if (-not $SkipDockerHelloWorld) {
      try {
        $helloWorldOutput = docker run --rm hello-world 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) {
          Add-Issue "docker run hello-world failed: $helloWorldOutput"
        }
      } catch {
        Add-Issue 'docker run hello-world failed.'
      }
    }
  }

  $hasDocker = Test-CommandAvailable -CommandName 'docker'
  if ($Step -eq 'Docker.DockerDesktop' -and -not $hasDocker) {
    Add-Issue 'docker is not installed or not on PATH.'
  }

  # Docker's own step says nothing about wslc, which can fail on a PC where Docker is fine.
  if ($Step -eq 'Docker.DockerDesktop') { return }

  $hasWslc = Test-CommandAvailable -CommandName 'wslc'

  if (-not $hasDocker -and -not $hasWslc) {
    Add-Issue 'Neither Docker (docker) nor WSL containers (wslc) is available. Configure at least one container workflow.'
  }

  if ($hasWslc) {
    try {
      $wslcHelp = (wslc --help 2>&1 | Out-String).Trim()
      if ([string]::IsNullOrWhiteSpace($wslcHelp)) {
        Add-Issue 'wslc is installed but help check returned no output.'
      }
    } catch {
      Add-Issue 'wslc help check failed.'
    }

    if (-not $SkipContainerSmokeTest -and -not $hasDocker) {
      try {
        $wslcListOutput = wslc container list 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) {
          Add-Issue "wslc container list failed: $wslcListOutput"
        }
      } catch {
        Add-Issue 'wslc container list failed.'
      }
    }
  }
}

function Test-Tools {
  foreach ($command in @('dotnet', 'git')) {
    if (-not (Test-CommandAvailable -CommandName $command)) {
      Add-Issue "$command is not installed or not on PATH."
    }
  }

  if (Test-CommandAvailable -CommandName 'dotnet') {
    try {
      $dotnetVersion = (dotnet --version).Trim()
      if ([string]::IsNullOrWhiteSpace($dotnetVersion)) {
        Add-Issue 'dotnet is installed but version check returned no output.'
      }
    } catch {
      Add-Issue 'dotnet version check failed.'
    }
  }

  if (Test-CommandAvailable -CommandName 'git') {
    try {
      $gitVersion = (git --version).Trim()
      if ([string]::IsNullOrWhiteSpace($gitVersion)) {
        Add-Issue 'git is installed but version check returned no output.'
      }
    } catch {
      Add-Issue 'git version check failed.'
    }
  }
}

$checks = [ordered]@{
  'dev-drive' = { Test-DevDrive }
  'wsl2-prerequisites' = { Test-Wsl2Prerequisites }
  'worktree-folders' = { Test-WorktreeFolders }
  'package-caches-on-dev-drive' = { Test-PackageCaches }
  'tools' = { Test-Tools }
  'backlog-checkout' = { Test-BacklogCheckout }
  'herdr' = { Test-Herdr }
  'Docker.DockerDesktop' = { Test-Containers }
}

foreach ($name in $checks.Keys) {
  if ([string]::IsNullOrWhiteSpace($Step) -or $Step -eq $name) {
    & $checks[$name]
  }
}

if ($warnings.Count -gt 0) {
  Write-Host 'Validation warnings:' -ForegroundColor Yellow
  foreach ($warning in $warnings) {
    Write-Host "- $warning" -ForegroundColor Yellow
  }
}

if ($issues.Count -gt 0) {
  Write-Host 'Validation failed:' -ForegroundColor Red
  foreach ($issue in $issues) {
    Write-Host "- $issue" -ForegroundColor Red
  }
  exit 1
}

if (-not [string]::IsNullOrWhiteSpace($Step)) {
  Write-Host "Check passed: $Step" -ForegroundColor Green
  exit 0
}

Write-Host 'Automated validation passed.' -ForegroundColor Green
Write-Host 'Manual checks still required for Office sign-in, Outlook/Teams sync, ReSharper visibility, SSMS connectivity, and Azure Storage Explorer access.'
exit 0
