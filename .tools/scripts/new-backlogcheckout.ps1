param(
  [string]$DevDrive = 'D:',
  [string]$Repository = 'https://github.com/JSdotNet/Backlog.git'
)

$ErrorActionPreference = 'Stop'

# Clones the Backlog repository to <DevDrive>\Repos\Backlog, the checkout install-herdr.ps1
# installs herdr's mods from. The repository is public, so this needs no sign-in.
# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). Run again, it leaves an existing checkout as it is: it may
# hold work of yours, so it is never pulled or reset here.

$checkout = "$DevDrive\Repos\Backlog"

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

if (-not (Test-Path -Path "$DevDrive\")) {
  Write-Error "Dev Drive '$DevDrive' does not exist."
  exit 1
}

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
  Write-Error 'git is not on PATH. Install Git for Windows first; nothing was changed.'
  exit 1
}

if (Test-Path -Path (Join-Path $checkout '.git')) {
  # Windows PowerShell stops on a native command's error output under 'Stop'; no origin reads as empty.
  $origin = try { (& git -C $checkout remote get-url origin 2>$null | Out-String).Trim() } catch { '' }
  if ($origin -notmatch '[/:]JSdotNet/Backlog(\.git)?$') {
    Write-Error "$checkout is a checkout of '$origin', not of the Backlog repository. Move it, then run this step again."
    exit 1
  }

  Write-Host "The Backlog checkout is already at $checkout; left as it is." -ForegroundColor Green
  exit 0
}

if ((Test-Path -Path $checkout) -and (Get-ChildItem -Path $checkout -Force | Select-Object -First 1)) {
  Write-Error "$checkout exists and is not empty, so the repository cannot be cloned there. Move it, then run this step again."
  exit 1
}

New-Item -ItemType Directory -Path "$DevDrive\Repos" -Force | Out-Null

Write-Host "Cloning $Repository to $checkout..."
& git clone --quiet $Repository $checkout
if ($LASTEXITCODE -ne 0) {
  Write-Error "git clone failed with exit code $LASTEXITCODE."
  exit 1
}

Write-Host "Cloned the Backlog repository to $checkout." -ForegroundColor Green
exit 0
