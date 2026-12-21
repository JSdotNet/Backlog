param(
  [string]$DevDrive = 'D:',
  [string]$CacheRoot = 'D:\.cache',
  # The Backlog checkout this script sits in; pass another one to check it instead.
  [string]$BacklogRoot = (Join-Path $PSScriptRoot '..\..'),
  [switch]$SkipDockerHelloWorld,
  [switch]$SkipContainerSmokeTest
)

$ErrorActionPreference = 'Stop'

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
  $npmCacheExpected,
  "$DevDrive\worktrees\claude",
  "$DevDrive\worktrees\herdr"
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

$commandsToCheck = @('dotnet', 'git', 'herdr-app', 'hc')
foreach ($command in $commandsToCheck) {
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

# Every mod and layout Backlog pins for herdr is installed (install-herdr.ps1 copies them).
$herdrLockPath = Join-Path $BacklogRoot 'plugins\backlog-herdr\mods.lock.json'
$herdrAppHome = if ($env:HERDR_APP_HOME) { $env:HERDR_APP_HOME } else { Join-Path $HOME '.config\herdr-app' }
if (Test-Path -Path $herdrLockPath -PathType Leaf) {
  try {
    $herdrLockEntries = @(ConvertFrom-Json -InputObject (Get-Content -Path $herdrLockPath -Raw) -NoEnumerate)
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
  Add-Warning "No herdr lock file at $herdrLockPath. herdr mod check skipped."
}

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

Write-Host 'Automated validation passed.' -ForegroundColor Green
Write-Host 'Manual checks still required for Office sign-in, Outlook/Teams sync, ReSharper visibility, SSMS connectivity, and Azure Storage Explorer access.'
