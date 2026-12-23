param(
  [string]$DevDrive = 'D:'
)

$ErrorActionPreference = 'Stop'

# Creates the folder Claude Desktop keeps its worktrees in. Safe to run twice.
# install-herdr.ps1 creates the herdr worktree folder.

$claudeWorktreePath = "$DevDrive\worktrees\claude"

if (-not (Test-Path -Path "$DevDrive\")) {
  Write-Error "Dev Drive '$DevDrive' does not exist."
  exit 1
}

if (Test-Path -Path $claudeWorktreePath -PathType Container) {
  Write-Host "Claude worktree folder already exists: $claudeWorktreePath" -ForegroundColor Green
} else {
  Write-Host "Creating Claude worktree folder: $claudeWorktreePath"
  New-Item -ItemType Directory -Path $claudeWorktreePath -Force | Out-Null
  Write-Host 'Created.' -ForegroundColor Green
}

Write-Host ''
Write-Host 'Manual step: point Claude Desktop at it in Settings > Claude Code > worktree location:'
Write-Host "  $claudeWorktreePath"
Write-Host 'Sessions that already exist keep their old worktrees.'
