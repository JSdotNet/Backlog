<#
.SYNOPSIS
  Removes stale git worktrees from every repository under a drive or folder.

.DESCRIPTION
  Finds git repositories under -Root, prunes worktree records whose folder is gone
  (keeping records of worktrees on other machines when .git is synced, e.g. by OneDrive),
  and removes linked worktrees that are clean and whose branch is merged into the
  repository's default branch or whose upstream branch was deleted on the remote.
  Dirty, locked, and unmerged worktrees are kept unless -IncludeUnmerged or -Force says otherwise.
  Run with -WhatIf first to see what would be removed.

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\ -Fetch -WhatIf

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\Repos -Fetch -DeleteBranch
#>
[CmdletBinding(SupportsShouldProcess)]
param(
  [string]$Root = 'D:\',
  [int]$MaxDepth = 4,
  [switch]$Fetch,
  [switch]$IncludeUnmerged,
  [switch]$DeleteBranch,
  [switch]$Force
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
  throw 'git is not installed or not on PATH.'
}

$skipNames = @('node_modules', 'bin', 'obj', '.vs', '.cache', '$RECYCLE.BIN', 'System Volume Information')

function Find-GitRepositories([string]$Path, [int]$Depth) {
  if (Test-Path -LiteralPath (Join-Path $Path '.git') -PathType Container) {
    return $Path
  }
  if ($Depth -ge $MaxDepth) { return }
  Get-ChildItem -LiteralPath $Path -Directory -Force -ErrorAction SilentlyContinue |
    Where-Object { $skipNames -notcontains $_.Name -and -not $_.LinkType } |
    ForEach-Object { Find-GitRepositories $_.FullName ($Depth + 1) }
}

function Invoke-Git([string]$Repo, [string[]]$Arguments) {
  $output = & git -C $Repo @Arguments 2>&1
  [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = @($output | ForEach-Object { "$_" }) }
}

function Get-DefaultBranch([string]$Repo) {
  $result = Invoke-Git $Repo @('symbolic-ref', '--short', 'refs/remotes/origin/HEAD')
  if ($result.ExitCode -eq 0) { return $result.Output[0] }
  foreach ($candidate in 'main', 'master') {
    if ((Invoke-Git $Repo @('rev-parse', '--verify', '--quiet', "refs/heads/$candidate")).ExitCode -eq 0) { return $candidate }
  }
}

function Get-NormalizedPath([string]$Path) {
  [IO.Path]::GetFullPath(($Path -replace '/', '\')).TrimEnd('\')
}

# A missing path whose drive or user profile folder does not exist here was created on another machine.
function Test-ForeignPath([string]$Path) {
  $drive = [IO.Path]::GetPathRoot($Path)
  if (-not (Test-Path -LiteralPath $drive)) { return $true }
  if ($Path -match '^([A-Za-z]:\\Users\\[^\\]+)') { return -not (Test-Path -LiteralPath $Matches[1]) }
  $false
}

# A copied repository lists the original's worktrees; only remove those whose .git file points back here.
function Test-OwnedWorktree([string]$Path, [string]$AdminRoot) {
  $gitFile = Join-Path $Path '.git'
  if (-not (Test-Path -LiteralPath $gitFile -PathType Leaf)) { return $false }
  $target = ((Get-Content -LiteralPath $gitFile -Raw) -replace '^gitdir:\s*', '').Trim()
  (Get-NormalizedPath $target).StartsWith($AdminRoot + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Get-Worktrees([string]$Repo) {
  $entries = @()
  $current = $null
  foreach ($line in (Invoke-Git $Repo @('worktree', 'list', '--porcelain')).Output) {
    if ($line -like 'worktree *') {
      $current = [ordered]@{ Path = $line.Substring(9); Head = $null; Branch = $null; Locked = $false }
      $entries += $current
    } elseif ($line -like 'HEAD *') {
      $current.Head = $line.Substring(5)
    } elseif ($line -like 'branch refs/heads/*') {
      $current.Branch = $line.Substring(18)
    } elseif ($line -like 'locked*') {
      $current.Locked = $true
    }
  }
  # The first entry is the main worktree, which is never removed.
  $entries | Select-Object -Skip 1
}

$results = @()
$repos = @(Find-GitRepositories (Resolve-Path -LiteralPath $Root).Path 0)
Write-Host "Found $($repos.Count) repositories under $Root."

$repoIndex = 0
foreach ($repo in $repos) {
  $repoIndex++
  Write-Progress -Id 1 -Activity 'Cleaning worktrees' -Status "$repoIndex/$($repos.Count) $repo" -PercentComplete (100 * ($repoIndex - 1) / $repos.Count)
  # e.g. a CI runner workspace owned by another account fails git's safe.directory check.
  $commonDir = Invoke-Git $repo @('rev-parse', '--path-format=absolute', '--git-common-dir')
  if ($commonDir.ExitCode -ne 0) {
    Write-Warning "Skipped ${repo}: $($commonDir.Output | Select-Object -First 1)"
    continue
  }
  if ($Fetch) {
    $fetchResult = Invoke-Git $repo @('fetch', '--all', '--prune', '--quiet')
    if ($fetchResult.ExitCode -ne 0) { Write-Warning "Fetch failed for ${repo}: $($fetchResult.Output -join ' ')" }
  }
  $defaultBranch = Get-DefaultBranch $repo
  $adminRoot = Get-NormalizedPath (Join-Path $commonDir.Output[0] 'worktrees')
  $worktrees = @(Get-Worktrees $repo)
  $wtIndex = 0
  foreach ($wt in $worktrees) {
    $reason = $null
    $wtPath = Get-NormalizedPath $wt.Path
    $wtIndex++
    Write-Progress -Id 2 -ParentId 1 -Activity $repo -Status "$wtIndex/$($worktrees.Count) $wtPath" -PercentComplete (100 * ($wtIndex - 1) / $worktrees.Count)

    # Never use 'git worktree prune': it would also drop records of worktrees on other machines.
    if (-not (Test-Path -LiteralPath $wtPath)) {
      $adminDir = Get-ChildItem -LiteralPath $adminRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { (Test-Path -LiteralPath (Join-Path $_.FullName 'gitdir')) -and (Get-NormalizedPath (Split-Path (Get-Content -LiteralPath (Join-Path $_.FullName 'gitdir') -Raw).Trim())) -eq $wtPath } |
        Select-Object -First 1
      $action = 'Kept'
      if (Test-ForeignPath $wtPath) { $reason = 'folder is on another machine' }
      elseif ($wt.Locked -and -not $Force) { $reason = 'locked' }
      elseif (-not $adminDir) { $reason = 'worktree record not found' }
      elseif ($PSCmdlet.ShouldProcess($wtPath, 'Prune missing worktree record')) {
        Remove-Item -LiteralPath $adminDir.FullName -Recurse -Force
        $action = 'Pruned'
      } else { $action = 'Would prune' }
      Write-Host "  $action $wtPath$(if ($reason) { " ($reason)" })"
      $results += [pscustomobject]@{ Repository = $repo; Worktree = $wtPath; Branch = $wt.Branch; Action = $action; Reason = $reason }
      continue
    }

    $merged = $defaultBranch -and (Invoke-Git $repo @('merge-base', '--is-ancestor', $wt.Head, $defaultBranch)).ExitCode -eq 0
    $gone = $wt.Branch -and ((Invoke-Git $repo @('for-each-ref', '--format=%(upstream:track)', "refs/heads/$($wt.Branch)")).Output -join '') -eq '[gone]'
    $dirty = (Invoke-Git $wtPath @('status', '--porcelain')).Output.Count -gt 0

    if (-not (Test-OwnedWorktree $wtPath $adminRoot)) { $reason = 'belongs to another repository (copied .git?)' }
    elseif ($wt.Locked -and -not $Force) { $reason = 'locked' }
    elseif ($dirty -and -not $Force) { $reason = 'uncommitted changes' }
    elseif (-not ($merged -or $gone -or $IncludeUnmerged)) { $reason = 'not merged' }

    $action = 'Kept'
    if (-not $reason -and $PSCmdlet.ShouldProcess($wtPath, 'git worktree remove')) {
      $removeArgs = @('worktree', 'remove', $wtPath)
      if ($Force) { $removeArgs += @('--force', '--force') }
      $remove = Invoke-Git $repo $removeArgs
      if ($remove.ExitCode -eq 0) {
        $action = 'Removed'
        $isDefault = $defaultBranch -and ($defaultBranch -replace '^origin/', '') -eq $wt.Branch
        if ($DeleteBranch -and $wt.Branch -and -not $isDefault) {
          # A squash-merged branch is not an ancestor of the default branch; a gone upstream allows -D.
          $deleteFlag = if ($merged) { '-d' } elseif ($gone -or $Force) { '-D' } else { $null }
          if ($deleteFlag -and (Invoke-Git $repo @('branch', $deleteFlag, $wt.Branch)).ExitCode -eq 0) {
            $action = 'Removed + branch deleted'
          }
        }
      } else {
        $action = 'Failed'
        $reason = $remove.Output -join ' '
      }
    } elseif (-not $reason) {
      $action = 'Would remove'
    }

    Write-Host "  $action $wtPath$(if ($reason) { " ($reason)" })"
    $results += [pscustomobject]@{
      Repository = $repo
      Worktree   = $wtPath
      Branch     = if ($wt.Branch) { $wt.Branch } else { '(detached)' }
      Action     = $action
      Reason     = $reason
    }
  }
}

Write-Progress -Id 1 -Activity 'Cleaning worktrees' -Completed

if ($results.Count -eq 0) {
  Write-Host 'No linked worktrees found.'
} else {
  $results | Sort-Object Action, Repository |
    Format-Table @{ n = 'Repository'; e = { Split-Path $_.Repository -Leaf } }, Worktree, Branch, Action, Reason -AutoSize
  $results | Group-Object Action | ForEach-Object { Write-Host "$($_.Name): $($_.Count)" }
}
