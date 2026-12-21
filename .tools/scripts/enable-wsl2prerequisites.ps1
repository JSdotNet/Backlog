# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done), 3010 (restart needed) or 1 (failed). It never restarts the PC itself; the app
# restarts it, or the person does.

$ErrorActionPreference = 'Stop'

Write-Host 'Starting WSL 2 prerequisites setup...'
Write-Host 'This may take a few minutes and can be quiet between steps.'

function Invoke-Dism {
  param([string[]]$Arguments)

  $output = & dism.exe @Arguments 2>&1 | Out-String
  $exitCode = $LASTEXITCODE

  return [pscustomobject]@{
    ExitCode = $exitCode
    Output = $output
  }
}

function Test-FeatureEnabled {
  param([string]$FeatureName)

  $result = Invoke-Dism -Arguments @('/Online', '/Get-FeatureInfo', "/FeatureName:$FeatureName")
  if ($result.ExitCode -ne 0) {
    throw "dism /Get-FeatureInfo failed for '$FeatureName'. Output: $($result.Output.Trim())"
  }

  return $result.Output -match 'State\s*:\s*Enabled'
}

function Test-IsAdministrator {
  $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
  $principal = New-Object Security.Principal.WindowsPrincipal($identity)
  return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdministrator)) {
  Write-Host 'Admin check failed. Re-run this script in an elevated PowerShell window.' -ForegroundColor Red
  Write-Error 'This script must run in an elevated PowerShell session (Run as Administrator).'
  exit 1
}

Write-Host 'Admin check passed.' -ForegroundColor Green

$features = @(
  'VirtualMachinePlatform',
  'Microsoft-Windows-Subsystem-Linux',
  'HypervisorPlatform'
)

$restartRequired = $false

foreach ($feature in $features) {
  try {
    Write-Host "Checking feature state: $feature"
    if (Test-FeatureEnabled -FeatureName $feature) {
      Write-Host "Feature already enabled: $feature"
      continue
    }

    Write-Host "Enabling feature: $feature"
    $result = Invoke-Dism -Arguments @('/Online', '/Enable-Feature', "/FeatureName:$feature", '/All', '/NoRestart')
    # 3010 is DISM's "done, restart needed"; the feature reads Enable Pending until the restart.
    if ($result.ExitCode -eq 3010) {
      Write-Host "Enabled feature, restart needed: $feature"
      $restartRequired = $true
      continue
    }

    if ($result.ExitCode -ne 0) {
      throw "dism /Enable-Feature failed for '$feature'. Output: $($result.Output.Trim())"
    }

    Write-Host "Enabled feature: $feature"
    if ($result.Output -match 'restart' -or $result.Output -match 'reboot' -or -not (Test-FeatureEnabled -FeatureName $feature)) {
      $restartRequired = $true
    }
  } catch {
    Write-Error "Failed to enable optional feature '$feature': $($_.Exception.Message)"
    exit 1
  }
}

try {
  Write-Host 'Configuring hypervisor launch type...'
  & bcdedit /set hypervisorlaunchtype auto | Out-Null
  if ($LASTEXITCODE -ne 0) {
    throw 'bcdedit returned a non-zero exit code.'
  }
  Write-Host 'Configured hypervisor launch type: auto'
} catch {
  Write-Error "Failed to configure hypervisor launch type: $($_.Exception.Message)"
  exit 1
}

try {
  Write-Host 'Verifying WSL optional components...'
  & wsl.exe --install --no-distribution | Out-Null
  if ($LASTEXITCODE -eq 0) {
    Write-Host 'WSL optional components install check completed.'
  }
} catch {
  Write-Warning 'wsl --install --no-distribution reported an error. Continue with validation after reboot.'
}

if ($restartRequired) {
  Write-Host ''
  Write-Host 'Done. Windows has to restart before WSL 2 can run.'
  Write-Host 'If WSL still reports virtualization disabled after the restart, turn on VT-x/SVM in the BIOS/UEFI.'
  exit 3010
}

Write-Host 'Done. The WSL 2 features were already on.'
exit 0
