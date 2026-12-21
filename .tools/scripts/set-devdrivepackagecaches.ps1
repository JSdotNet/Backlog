param(
  [string]$CacheRoot = 'D:\.cache'
)

$ErrorActionPreference = 'Stop'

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

if (Get-Command npm -ErrorAction SilentlyContinue) {
  npm config set cache $npmCache --global | Out-Null
} else {
  Write-Warning 'npm is not installed or not on PATH. npm cache location was prepared but not applied.'
}

Write-Host 'Configured package manager caches:'
Write-Host "- NUGET_PACKAGES=$nugetPackages"
Write-Host "- NUGET_HTTP_CACHE_PATH=$nugetHttpCache"
Write-Host "- npm cache=$npmCache"
Write-Host 'Restart your terminal and IDE to apply environment variable changes.'
