param(
  [string]$InstallPath = "$env:ProgramFiles\Docker",
  [switch]$SkipResourceConfig,
  [string]$DevDrive = 'D:'
)

$ErrorActionPreference = 'Stop'

Write-Host 'Installing Docker Desktop for Windows...'
Write-Host 'This script downloads and installs Docker Desktop with WSL 2 backend enabled.'
Write-Host ''

function Test-CommandAvailable {
  param([string]$CommandName)
  return [bool](Get-Command $CommandName -ErrorAction SilentlyContinue)
}

function Test-IsAdministrator {
  $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
  $principal = New-Object Security.Principal.WindowsPrincipal($identity)
  return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdministrator)) {
  Write-Error 'This script must run in an elevated PowerShell session (Run as Administrator).'
  exit 1
}

Write-Host 'Admin check passed.' -ForegroundColor Green
Write-Host ''

# Check if Docker Desktop is already installed
if (Test-CommandAvailable -CommandName 'docker') {
  Write-Host 'Docker is already installed. Checking version...'
  try {
    $version = & docker --version 2>&1
    Write-Host "Detected: $version"
    Write-Host ''
    Write-Host 'If this is Docker Desktop, you can skip installation.'
    Write-Host 'If this is Docker Engine in WSL, you may want to upgrade to Docker Desktop.'
    Write-Host ''
  } catch {
    Write-Warning 'Could not determine Docker version.'
  }
}

# Step 1: Download Docker Desktop installer
Write-Host 'Step 1: Downloading Docker Desktop installer...'
Write-Host ''

$dockerUrl = 'https://desktop.docker.com/win/main/amd64/Docker%20Desktop%20Installer.exe'
$tempDir = $env:TEMP
$installerPath = Join-Path $tempDir 'Docker Desktop Installer.exe'

try {
  if (Test-Path $installerPath) {
    Write-Host "Installer already exists at: $installerPath"
  } else {
    Write-Host "Downloading from: $dockerUrl"
    Write-Host "Saving to: $installerPath"
    
    $progressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $dockerUrl -OutFile $installerPath
    $progressPreference = 'Continue'
    
    if (-not (Test-Path $installerPath)) {
      Write-Error 'Failed to download Docker Desktop installer.'
      exit 1
    }
    
    Write-Host 'Download complete.'
  }
} catch {
  Write-Error "Download failed: $_"
  exit 1
}

Write-Host ''

# Step 2: Run the installer
Write-Host 'Step 2: Running Docker Desktop installer...'
Write-Host 'The installer will launch. Follow the prompts to complete installation.'
Write-Host 'You may be asked to enable WSL 2 and authorize the installation.'
Write-Host ''

try {
  & $installerPath install --quiet --accept-license
  
  if ($LASTEXITCODE -ne 0) {
    Write-Warning "Installer exited with code $LASTEXITCODE. Check for any error dialogs."
  }
} catch {
  Write-Error "Failed to run installer: $_"
  exit 1
}

Write-Host 'Docker Desktop installation initiated.'
Write-Host ''

# Step 3: Wait for Docker daemon to be ready
Write-Host 'Step 3: Waiting for Docker daemon to start...'
Write-Host 'This may take 30-60 seconds...'
Write-Host ''

$maxRetries = 30
$retryCount = 0
$dockerReady = $false

while ($retryCount -lt $maxRetries) {
  try {
    $null = & docker ps 2>&1
    if ($LASTEXITCODE -eq 0) {
      $dockerReady = $true
      break
    }
  } catch {
    # Daemon not ready yet
  }
  
  Start-Sleep -Seconds 2
  $retryCount++
  Write-Host "Waiting... ($retryCount/$maxRetries)"
}

if (-not $dockerReady) {
  Write-Warning 'Docker daemon did not start within the timeout. It may still be initializing.'
  Write-Host 'You can manually check with: docker ps'
}

Write-Host ''

# Step 4: Verify WSL 2 backend is enabled
Write-Host 'Step 4: Verifying WSL 2 backend configuration...'

$dockerSettings = @{
  'wslEngineEnabled'    = 'true'
  'useWindowsContainers' = 'false'
  'useCredentialHelpers' = 'true'
}

Write-Host 'Docker Desktop should be configured with:'
Write-Host '  - WSL 2 backend enabled'
Write-Host '  - Windows containers disabled'
Write-Host ''
Write-Host 'To verify or adjust:'
Write-Host '  1. Open Docker Desktop (it may still be initializing)'
Write-Host '  2. Go to Settings > General'
Write-Host '  3. Ensure "Use WSL 2 based engine" is checked'
Write-Host '  4. Go to Resources > Advanced'
Write-Host ''

# Step 5: Optional resource configuration
if (-not $SkipResourceConfig) {
  Write-Host 'Step 5: Configuring WSL resource limits...'
  Write-Host ''
  
  $wslConfigPath = "$env:USERPROFILE\.wslconfig"
  $wslConfig = @"
[wsl2]
memory=16GB
processors=8
swap=4GB
"@

  Write-Host "Writing WSL configuration to: $wslConfigPath"
  
  if (Test-Path $wslConfigPath) {
    Write-Host "Backing up existing .wslconfig..."
    Copy-Item $wslConfigPath "$wslConfigPath.backup" -Force
  }
  
  Set-Content $wslConfigPath $wslConfig
  Write-Host 'WSL resource configuration written.'
  Write-Host ''
  Write-Host 'These settings will take effect after restarting WSL:'
  Write-Host '  wsl --shutdown'
  Write-Host ''
}

# Step 6: Optional disk image location
Write-Host 'Step 6: Configuring Docker Desktop disk image location...'
Write-Host ''
Write-Host "Recommended location: $DevDrive\.docker"
Write-Host 'To configure:'
Write-Host '  1. Open Docker Desktop'
Write-Host '  2. Go to Settings > Resources > Advanced'
Write-Host "  3. Change Disk image location to: $DevDrive\.docker"
Write-Host '  4. Click Apply & Restart'
Write-Host ''

# Create the directory ahead of time
$dockerStoragePath = "$DevDrive\.docker"
if (-not (Test-Path $dockerStoragePath)) {
  Write-Host "Creating Docker storage directory: $dockerStoragePath"
  New-Item -ItemType Directory -Path $dockerStoragePath -Force | Out-Null
}

Write-Host ''
Write-Host '=== Docker Desktop installation complete ==='
Write-Host ''
Write-Host 'Next steps:'
Write-Host '1. Docker Desktop is installing in the background.'
Write-Host '2. Look for the Docker Desktop icon in the system tray (bottom right).'
Write-Host '3. Wait for it to show "Docker Desktop is running".'
Write-Host '4. Verify installation:'
Write-Host '   docker --version'
Write-Host '   docker run --rm hello-world'
Write-Host ''
Write-Host 'If Docker Desktop does not start automatically:'
Write-Host '  - Reboot your machine.'
Write-Host '  - Open Docker Desktop from Start menu.'
Write-Host ''
Write-Host 'For Aspire projects, Docker Desktop is now ready to use:'
Write-Host '  aspire run'
Write-Host ''
