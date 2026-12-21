param(
  [string]$InstallPath = "$env:ProgramFiles\Docker",
  [switch]$SkipResourceConfig,
  [string]$DevDrive = 'D:'
)

$ErrorActionPreference = 'Stop'

# A setup step of the Dev PCs app, run as administrator: asks nothing, can run again without
# harm, and ends with exit 0 (done), 3010 (restart needed) or 1 (failed). Run again, it skips
# the install when Docker Desktop is there and leaves a .wslconfig that already holds these
# limits alone; any other .wslconfig is backed up before it is replaced.

Write-Host 'Installing Docker Desktop for Windows with the WSL 2 backend...'
Write-Host ''

function Test-IsAdministrator {
  $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
  $principal = New-Object Security.Principal.WindowsPrincipal($identity)
  return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdministrator)) {
  Write-Error 'This script must run in an elevated PowerShell session (Run as Administrator).'
  exit 1
}

$restartRequired = $false
$dockerDesktopExe = Join-Path $InstallPath 'Docker\Docker Desktop.exe'

# Step 1: install, unless Docker Desktop is already there
if (Test-Path -Path $dockerDesktopExe) {
  Write-Host "Step 1: Docker Desktop is already installed at $dockerDesktopExe; skipping the installer."
} else {
  Write-Host 'Step 1: Downloading the Docker Desktop installer...'

  $dockerUrl = 'https://desktop.docker.com/win/main/amd64/Docker%20Desktop%20Installer.exe'
  $installerPath = Join-Path $env:TEMP 'Docker Desktop Installer.exe'

  try {
    $progressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $dockerUrl -OutFile $installerPath
    $progressPreference = 'Continue'
  } catch {
    Write-Error "Download failed: $_"
    exit 1
  }

  Write-Host 'Running the installer quietly...'
  try {
    $process = Start-Process -FilePath $installerPath -ArgumentList @('install', '--quiet', '--accept-license', '--backend=wsl-2') -Wait -PassThru
  } catch {
    Write-Error "The installer could not start: $_"
    exit 1
  }

  switch ($process.ExitCode) {
    0 { Write-Host 'The installer finished.' }
    { $_ -in 3010, 1641 } {
      Write-Host 'The installer finished; Windows has to restart to complete it.'
      $restartRequired = $true
    }
    default {
      Write-Error "The Docker Desktop installer failed with exit code $($process.ExitCode)."
      exit 1
    }
  }

  if (-not (Test-Path -Path $dockerDesktopExe)) {
    Write-Error "The installer reported success, but $dockerDesktopExe is not there."
    exit 1
  }
}

Write-Host ''

# Step 2: WSL resource limits, backing up any other .wslconfig first
if (-not $SkipResourceConfig) {
  Write-Host 'Step 2: Configuring WSL resource limits...'

  $wslConfigPath = "$env:USERPROFILE\.wslconfig"
  $wslConfig = @"
[wsl2]
memory=16GB
processors=8
swap=4GB
"@

  $current = if (Test-Path -Path $wslConfigPath) { (Get-Content -Path $wslConfigPath -Raw) } else { $null }

  if ($null -ne $current -and $current.Trim() -eq $wslConfig.Trim()) {
    Write-Host "$wslConfigPath already holds these limits; left as it is."
  } else {
    if ($null -ne $current) {
      $backupPath = "$wslConfigPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
      Write-Host "Backing up the existing .wslconfig to $backupPath"
      Copy-Item -Path $wslConfigPath -Destination $backupPath -Force
    }

    Set-Content -Path $wslConfigPath -Value $wslConfig
    Write-Host "Wrote $wslConfigPath. It takes effect after wsl --shutdown."
  }

  Write-Host ''
}

# Step 3: the folder for the disk image; moving the image there stays a step by hand
$dockerStoragePath = "$DevDrive\.docker"
if (Test-Path -Path "$DevDrive\") {
  if (-not (Test-Path -Path $dockerStoragePath)) {
    Write-Host "Step 3: Creating the folder for Docker's disk image: $dockerStoragePath"
    New-Item -ItemType Directory -Path $dockerStoragePath -Force | Out-Null
  } else {
    Write-Host "Step 3: The folder for Docker's disk image exists: $dockerStoragePath"
  }

  Write-Host "Move the disk image there by hand: Docker Desktop > Settings > Resources > Advanced > Disk image location."
} else {
  Write-Host "Step 3: $DevDrive does not exist, so no folder for Docker's disk image was made."
}

Write-Host ''

if ($restartRequired) {
  Write-Host 'Done. Restart Windows to finish installing Docker Desktop.'
  exit 3010
}

Write-Host 'Done. Docker Desktop starts when you sign in; check it with docker run --rm hello-world.'
exit 0
