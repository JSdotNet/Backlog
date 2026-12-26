<#
.SYNOPSIS
  Reports the git worktrees under a drive or folder that can go, and removes only the ones named.

.DESCRIPTION
  Finds git repositories under -Root and reports each linked worktree whose folder is on this PC:
  whether it can be removed and why, its size, and when a file in it was last written. A worktree
  can be removed when it is clean and its branch is merged into the repository's default branch, or
  its upstream branch was deleted on the remote. Open changes, locked and unmerged worktrees stay,
  and so does one that belongs to another repository (a copied .git) or has a folder that cannot be
  read, which may hide a recent write.

  Nothing is removed unless -Worktree names it. Each named worktree is checked against the same
  rules first, so one that changed since the report stays, with its reason. With -InUseSince, a
  named worktree in which any file, ignored ones included, was written at or after that time stays
  too: somebody is working in it. The record of a worktree whose folder is on another machine (a
  .git synced by OneDrive) is never pruned, and 'git worktree prune' is never run.

  -IncludeUnmerged and -Force widen what -Worktree removes and -DeleteBranch deletes its branch too;
  they are for a person at the console. The Dev PCs app passes none of them.

  The size and newest-write walk does not follow junctions or symbolic links, so nothing is counted
  twice and no link target is walked. Runs on Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\ -Fetch
  Lists every worktree under D:\ with its verdict and size, and removes nothing.

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\ -Fetch -Report
  The same report as JSON on stdout, as the Dev PCs app reads it.

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\ -Worktree D:\worktrees\Backlog\quiet-otter -WhatIf
  Says whether that worktree would be removed; without -WhatIf it removes it.

.EXAMPLE
  .\clear-gitworktrees.ps1 -Root D:\ -Worktree D:\worktrees\Backlog\quiet-otter -InUseSince 2026-12-20T10:00:00Z
  Removes it unless a file in it was written since then, as the Dev PCs app asks.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
  [Parameter(Mandatory)]
  [string]$Root,
  [int]$MaxDepth = 4,
  [switch]$Fetch,
  # The report as JSON on stdout: repository, worktree, branch, verdict, reason, sizeBytes, lastWriteUtc.
  [switch]$Report,
  # The worktrees to remove. Several may also be passed as one argument separated by '|', which no
  # Windows path holds: powershell.exe -File cannot pass an array.
  [string[]]$Worktree,
  # The removal's outcome as JSON on stdout: repository, worktree, branch, action, reason, inUse.
  [switch]$Json,
  # A UTC time, as 2026-12-20T10:00:00Z: a named worktree with a file written at or after it is kept.
  [string]$InUseSince,
  [switch]$IncludeUnmerged,
  [switch]$DeleteBranch,
  [switch]$Force
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell can hang on its first JSON call, where System.Web starts its performance counters;
# with webengine4.dll loaded first it does not.
# Each script holds this itself, because the Dev PCs app copies them one by one.
if ($PSVersionTable.PSVersion.Major -lt 6) {
  Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
  [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
}

$wanted = @($Worktree | ForEach-Object { "$_" -split '\|' } | Where-Object { $_.Trim() })
$removeMode = $wanted.Count -gt 0
if ($Report -and $removeMode) { throw '-Report lists the worktrees and -Worktree removes them; pass one of the two.' }

$inUseCutOff = $null
if ($InUseSince) {
  $inUseCutOff = [DateTime]::Parse($InUseSince, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
}

$jsonOutput = $Report -or ($removeMode -and $Json)
if ($jsonOutput) {
  # stdout carries the JSON alone: no progress, and warnings go to stderr.
  $ProgressPreference = 'SilentlyContinue'
  [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
}

function Write-Line([string]$Text) {
  if (-not $jsonOutput) { Write-Host $Text }
}

function Write-Problem([string]$Text) {
  if ($jsonOutput) { [Console]::Error.WriteLine("WARNING: $Text") } else { Write-Warning $Text }
}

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
  # git writes progress and hints to stderr; with 'Stop' Windows PowerShell 5.1 would throw on them.
  $previous = $ErrorActionPreference
  $ErrorActionPreference = 'Continue'
  try {
    $output = & git -C $Repo @Arguments 2>&1
  } finally {
    $ErrorActionPreference = $previous
  }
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

# The keep rules: whether a worktree on this PC can go, and why.
function Get-Verdict($Repo, $Wt, [string]$WtPath, [string]$AdminRoot, [string]$DefaultBranch) {
  $merged = [bool]($DefaultBranch -and $Wt.Head -and (Invoke-Git $Repo @('merge-base', '--is-ancestor', $Wt.Head, $DefaultBranch)).ExitCode -eq 0)
  $gone = [bool]($Wt.Branch -and ((Invoke-Git $Repo @('for-each-ref', '--format=%(upstream:track)', "refs/heads/$($Wt.Branch)")).Output -join '') -eq '[gone]')
  # A status that fails prints an error, which counts as open changes: the worktree stays.
  $dirty = (Invoke-Git $WtPath @('status', '--porcelain')).Output.Count -gt 0

  $removable = $false
  if (-not (Test-OwnedWorktree $WtPath $AdminRoot)) { $reason = 'Belongs to another repository' }
  elseif ($Wt.Locked -and -not $Force) { $reason = 'Is locked' }
  elseif ($dirty -and -not $Force) { $reason = 'Has open changes' }
  elseif ($merged) { $removable = $true; $reason = 'Branch is merged' }
  elseif ($gone) { $removable = $true; $reason = 'Branch is gone on the remote' }
  elseif ($IncludeUnmerged) { $removable = $true; $reason = 'Not merged; -IncludeUnmerged takes it' }
  else { $reason = 'Branch is not merged' }

  [pscustomobject]@{ Removable = $removable; Reason = $reason; Merged = $merged; Gone = $gone }
}

# The bytes a folder holds, its newest file write, ignored files included, and whether a folder in it
# could not be read, in one walk that never follows a link.
function Get-FolderStats([string]$Path) {
  $size = [long]0
  $newest = $null
  $unreadable = $false
  $pending = New-Object 'System.Collections.Generic.Stack[System.IO.DirectoryInfo]'
  $pending.Push((New-Object System.IO.DirectoryInfo $Path))
  while ($pending.Count -gt 0) {
    $folder = $pending.Pop()
    try { $entries = $folder.GetFileSystemInfos() } catch { $unreadable = $true; continue }
    foreach ($entry in $entries) {
      if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
      if ($entry -is [IO.DirectoryInfo]) { $pending.Push($entry); continue }
      $size += $entry.Length
      if ($null -eq $newest -or $entry.LastWriteTimeUtc -gt $newest) { $newest = $entry.LastWriteTimeUtc }
    }
  }
  [pscustomobject]@{ SizeBytes = $size; LastWriteUtc = $newest; Unreadable = $unreadable }
}

function Get-FailureReason([string[]]$Output) {
  $text = ($Output -join ' ').Trim()
  if ($text -match 'Permission denied|being used|Invalid argument|Directory not empty|Device or resource busy') {
    return 'Another program is using a file in it. Close that program and try again.'
  }
  "git could not remove it: $text"
}

$rootPath = (Resolve-Path -LiteralPath $Root).Path
$wantedPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($path in $wanted) { [void]$wantedPaths.Add((Get-NormalizedPath $path.Trim())) }
$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)

$results = @()
$repos = @(Find-GitRepositories $rootPath 0)
Write-Line "Found $($repos.Count) repositories under $Root."

$repoIndex = 0
foreach ($repo in $repos) {
  $repoIndex++
  Write-Progress -Id 1 -Activity 'Checking worktrees' -Status "$repoIndex/$($repos.Count) $repo" -PercentComplete (100 * ($repoIndex - 1) / $repos.Count)
  # e.g. a CI runner workspace owned by another account fails git's safe.directory check.
  $commonDir = Invoke-Git $repo @('rev-parse', '--path-format=absolute', '--git-common-dir')
  if ($commonDir.ExitCode -ne 0) {
    Write-Problem "Skipped ${repo}: $($commonDir.Output | Select-Object -First 1)"
    continue
  }
  if ($Fetch) {
    $fetchResult = Invoke-Git $repo @('fetch', '--all', '--prune', '--quiet')
    if ($fetchResult.ExitCode -ne 0) { Write-Problem "Fetch failed for ${repo}: $($fetchResult.Output -join ' ')" }
  }
  $defaultBranch = Get-DefaultBranch $repo
  $adminRoot = Get-NormalizedPath (Join-Path $commonDir.Output[0] 'worktrees')

  foreach ($wt in @(Get-Worktrees $repo)) {
    $wtPath = Get-NormalizedPath $wt.Path
    $branch = if ($wt.Branch) { $wt.Branch } else { '(detached)' }
    if ($removeMode -and -not $wantedPaths.Contains($wtPath)) { continue }
    [void]$seen.Add($wtPath)

    if (-not (Test-Path -LiteralPath $wtPath)) {
      # Nothing to report or free; only a record passed by name, whose folder was on this PC, is pruned.
      if (-not $removeMode) { continue }
      $adminDir = Get-ChildItem -LiteralPath $adminRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { (Test-Path -LiteralPath (Join-Path $_.FullName 'gitdir')) -and (Get-NormalizedPath (Split-Path (Get-Content -LiteralPath (Join-Path $_.FullName 'gitdir') -Raw).Trim())) -eq $wtPath } |
        Select-Object -First 1
      $action = 'Kept'
      $reason = $null
      if (Test-ForeignPath $wtPath) { $reason = 'Folder is on another PC' }
      elseif ($wt.Locked -and -not $Force) { $reason = 'Is locked' }
      elseif (-not $adminDir) { $reason = 'Worktree record not found' }
      elseif ($PSCmdlet.ShouldProcess($wtPath, 'Prune missing worktree record')) {
        Remove-Item -LiteralPath $adminDir.FullName -Recurse -Force
        $action = 'Removed'
        $reason = 'Folder was already gone; its record is pruned'
      } else { $action = 'Would remove' }
      Write-Line "  $action $wtPath$(if ($reason) { " ($reason)" })"
      $results += [pscustomobject]@{ repository = $repo; worktree = $wtPath; branch = $branch; action = $action; reason = $reason }
      continue
    }

    $verdict = Get-Verdict $repo $wt $wtPath $adminRoot $defaultBranch
    $stats = Get-FolderStats $wtPath
    if ($stats.Unreadable) {
      # Before the verdict's own reason: git's warning about such a folder reads there as open changes.
      $verdict.Removable = $false
      $verdict.Reason = 'A folder in it cannot be read'
    }

    if (-not $removeMode) {
      $results += [pscustomobject]@{
        repository   = $repo
        worktree     = $wtPath
        branch       = $branch
        verdict      = if ($verdict.Removable) { 'removable' } else { 'keep' }
        reason       = $verdict.Reason
        sizeBytes    = $stats.SizeBytes
        lastWriteUtc = if ($null -ne $stats.LastWriteUtc) { $stats.LastWriteUtc.ToString('o') } else { $null }
      }
      continue
    }

    $action = 'Kept'
    $reason = $verdict.Reason
    $inUse = $false
    if ($verdict.Removable -and $null -ne $inUseCutOff -and $null -ne $stats.LastWriteUtc -and $stats.LastWriteUtc -ge $inUseCutOff) {
      $inUse = $true
      $reason = "A file in it was written since $($inUseCutOff.ToString('u'))"
    } elseif ($verdict.Removable -and $PSCmdlet.ShouldProcess($wtPath, 'git worktree remove')) {
      $removeArgs = @('worktree', 'remove', $wtPath)
      if ($Force) { $removeArgs += @('--force', '--force') }
      $remove = Invoke-Git $repo $removeArgs
      if ($remove.ExitCode -eq 0) {
        $action = 'Removed'
        $reason = $null
        $isDefault = $defaultBranch -and ($defaultBranch -replace '^origin/', '') -eq $wt.Branch
        if ($DeleteBranch -and $wt.Branch -and -not $isDefault) {
          # A squash-merged branch is not an ancestor of the default branch; a gone upstream allows -D.
          $deleteFlag = if ($verdict.Merged) { '-d' } elseif ($verdict.Gone -or $Force) { '-D' } else { $null }
          if ($deleteFlag -and (Invoke-Git $repo @('branch', $deleteFlag, $wt.Branch)).ExitCode -eq 0) {
            $reason = 'Branch deleted too'
          }
        }
      } else {
        $action = 'Failed'
        $reason = Get-FailureReason $remove.Output
      }
    } elseif ($verdict.Removable) {
      $action = 'Would remove'
    }

    Write-Line "  $action $wtPath$(if ($reason) { " ($reason)" })"
    $results += [pscustomobject]@{ repository = $repo; worktree = $wtPath; branch = $branch; action = $action; reason = $reason; inUse = $inUse }
  }
}

Write-Progress -Id 1 -Activity 'Checking worktrees' -Completed

if ($removeMode) {
  foreach ($path in $wantedPaths) {
    if (-not $seen.Contains($path)) {
      $results += [pscustomobject]@{ repository = $null; worktree = $path; branch = $null; action = 'Kept'; reason = "Not a worktree of a repository under $Root" }
    }
  }
}

if ($jsonOutput) {
  ConvertTo-Json -InputObject @($results) -Compress -Depth 3
} elseif ($results.Count -eq 0) {
  Write-Host 'No linked worktrees found.'
} elseif ($removeMode) {
  $results | Sort-Object action, repository |
    Format-Table @{ n = 'Repository'; e = { if ($_.repository) { Split-Path $_.repository -Leaf } } }, worktree, branch, action, reason -AutoSize
  $results | Group-Object action | ForEach-Object { Write-Host "$($_.Name): $($_.Count)" }
} else {
  $results | Sort-Object verdict, repository |
    Format-Table @{ n = 'Repository'; e = { Split-Path $_.repository -Leaf } }, worktree, branch, verdict, reason,
      @{ n = 'Size (GB)'; e = { '{0:N1}' -f ($_.sizeBytes / 1GB) }; a = 'Right' } -AutoSize
  $removable = @($results | Where-Object { $_.verdict -eq 'removable' })
  $freed = ($removable | Measure-Object sizeBytes -Sum).Sum
  Write-Host ("Can be removed: {0}, {1:N1} GB. Pass them to -Worktree to remove them." -f $removable.Count, ($freed / 1GB))
}
