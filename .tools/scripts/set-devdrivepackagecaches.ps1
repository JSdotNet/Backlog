param(
  [string]$CacheRoot = 'D:\.cache'
)

$ErrorActionPreference = 'Stop'

# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). Its row needs the Node.js row, because npm's cache is set here.

# The app starts this script with the PATH it started with; an earlier step may have added to it.
$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')

if (-not (Test-Path -Path (Split-Path -Path $CacheRoot -Qualifier))) {
  Write-Error "The drive of '$CacheRoot' does not exist."
  exit 1
}

if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
  Write-Error 'npm is not installed or not on PATH. Install Node.js first; nothing was changed.'
  exit 1
}

$nugetRoot = Join-Path $CacheRoot 'nuget'
$nugetPackages = Join-Path $nugetRoot 'packages'
$nugetHttpCache = Join-Path $nugetRoot 'http-cache'
$npmCache = Join-Path $CacheRoot 'npm'

$requiredDirectories = @(
  $CacheRoot,
  $nugetRoot,
  $nugetPackages,
  $nugetHttpCache,
  $npmCache
)

foreach ($directory in $requiredDirectories) {
  if (-not (Test-Path -Path $directory)) {
    New-Item -Path $directory -ItemType Directory -Force | Out-Null
  }
}

[Environment]::SetEnvironmentVariable('NUGET_PACKAGES', $nugetPackages, 'User')
[Environment]::SetEnvironmentVariable('NUGET_HTTP_CACHE_PATH', $nugetHttpCache, 'User')

npm config set cache $npmCache --global | Out-Null
if ($LASTEXITCODE -ne 0) {
  Write-Error "npm config set cache failed with exit code $LASTEXITCODE."
  exit 1
}

Write-Host 'Configured package manager caches:'
Write-Host "- NUGET_PACKAGES=$nugetPackages"
Write-Host "- NUGET_HTTP_CACHE_PATH=$nugetHttpCache"
Write-Host "- npm cache=$npmCache"
Write-Host 'Restart your terminal and IDE to apply environment variable changes.'
exit 0
