<#
.SYNOPSIS
  Reports the git worktrees under a drive or folder that can go, and removes only the ones named.

.DESCRIPTION
  Finds git repositories under -Root and reports each linked worktree whose folder is on this PC:
  whether it can be removed and why, its size, and when a file in it was last written. A worktree
  can be removed when it is clean and its branch is merged into the repository's default branch, or
  its upstream branch was deleted on the remote. Open changes, locked and unmerged worktrees stay,
  and so does one that belongs to another repository (a copied .git), one with another repository or
  worktree anywhere inside it, or one with a folder that cannot be read, which may hide a recent write.
  Git for Windows before 2.54.0 deletes what a junction or folder link leads to, so with such a git a
  worktree with one inside it stays too.

  Nothing is removed unless -Worktree names it. Each named worktree is checked against the same
  rules first, so one that changed since the report stays, with its reason. With -InUseSince, a
  named worktree in which any file, ignored ones included, was written at or after that time stays
  too: somebody is working in it. The record of a worktree whose folder is on another machine (a
  .git synced by OneDrive) is never pruned, and 'git worktree prune' is never run.

  git drops its record of a worktree even when a file held open keeps the folder from being deleted.
  So before a removal starts, this script notes the folder and what is in it under
  clear-gitworktrees in the repository's .git folder. What such a removal left behind is reported as
  one that can go, and is removed when named again, only while it is still that same folder with
  nothing new or changed in it. What a removal with -Force or -IncludeUnmerged left behind needs the
  same switch again. A folder without such a note is never removed.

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

# git hides untracked files where a person set status.showUntrackedFiles to no; its own check in
# 'worktree remove' reads the same setting.
$showUntracked = @('-c', 'status.showUntrackedFiles=normal')

# Whether a file that is there was marked assume-unchanged or skip-worktree, whose edits git never
# reports. A sparse checkout marks files that are not there. In doubt there is one.
function Test-UncheckedFile([string]$WtPath) {
  $files = Invoke-Git $WtPath @('-c', 'core.quotePath=true', 'ls-files', '-v')
  if ($files.ExitCode -ne 0) { return $true }
  foreach ($line in @($files.Output -cmatch '^[a-zS] ')) {
    $name = $line.Substring(2)
    # git quotes a name it had to escape, which cannot be looked up as it stands.
    if ($name.StartsWith('"') -or (Test-Path -LiteralPath (Join-Path $WtPath $name))) { return $true }
  }
  $false
}

# The keep rules: whether a worktree on this PC can go, and why.
function Get-Verdict($Repo, $Wt, [string]$WtPath, [string]$AdminRoot, [string]$DefaultBranch) {
  $merged = [bool]($DefaultBranch -and $Wt.Head -and (Invoke-Git $Repo @('merge-base', '--is-ancestor', $Wt.Head, $DefaultBranch)).ExitCode -eq 0)
  $gone = [bool]($Wt.Branch -and ((Invoke-Git $Repo @('for-each-ref', '--format=%(upstream:track)', "refs/heads/$($Wt.Branch)")).Output -join '') -eq '[gone]')
  # A status that fails prints an error, which counts as open changes: the worktree stays.
  $dirty = (Invoke-Git $WtPath ($showUntracked + @('status', '--porcelain'))).Output.Count -gt 0

  $removable = $false
  if (-not (Test-OwnedWorktree $WtPath $AdminRoot)) { $reason = 'Belongs to another repository' }
  elseif ($Wt.Locked -and -not $Force) { $reason = 'Is locked' }
  elseif ($dirty -and -not $Force) { $reason = 'Has open changes' }
  elseif ($merged) { $removable = $true; $reason = 'Branch is merged' }
  elseif ($gone) { $removable = $true; $reason = 'Branch is gone on the remote' }
  elseif ($IncludeUnmerged) { $removable = $true; $reason = 'Not merged; -IncludeUnmerged takes it' }
  else { $reason = 'Branch is not merged' }

  if ($removable -and -not $Force -and (Test-UncheckedFile $WtPath)) {
    $removable = $false
    $reason = 'Has a file git was told not to check for changes'
  }

  [pscustomobject]@{ Removable = $removable; Reason = $reason; Merged = $merged; Gone = $gone }
}

# Whether an entry is a link: a junction, a symbolic link or a mount point. OneDrive and others mark
# entries that are no link with a reparse point too, and what is in those belongs to the folder.
# Throws when it cannot be told.
function Test-Link([IO.FileSystemInfo]$Entry) {
  if (-not ($Entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
  if (-not ('ReparseTag.Kernel32' -as [type])) {
    Add-Type -Namespace ReparseTag -Name Kernel32 -MemberDefinition @'
[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstFileW(string path, [Out] byte[] data);
[DllImport("kernel32")] public static extern bool FindClose(IntPtr handle);
'@
  }
  # A WIN32_FIND_DATAW, whose dwReserved0 at byte 36 is the tag.
  $data = New-Object byte[] 592
  $path = if ($Entry.FullName.StartsWith('\\')) { $Entry.FullName } else { '\\?\' + $Entry.FullName }
  $handle = [ReparseTag.Kernel32]::FindFirstFileW($path, $data)
  if ($handle -eq [IntPtr](-1)) { throw "What kind of entry $($Entry.FullName) is cannot be read." }
  [void][ReparseTag.Kernel32]::FindClose($handle)
  # The name surrogate bit: the entry stands for another one.
  [bool]([BitConverter]::ToUInt32($data, 36) -band 0x20000000)
}

# One entry of a folder as a removal record holds it: a changed, replaced or moved entry gives another line.
# '|' parts the fields, because no Windows path holds it. A folder's write time is left out: deleting
# what is in it changes that.
function Get-EntryLine([IO.FileSystemInfo]$Entry, [string]$Folder) {
  $name = $Entry.FullName.Substring($Folder.Length + 1)
  $created = $Entry.CreationTimeUtc.Ticks
  if (Test-Link $Entry) { return "L||$created|$($Entry.LastWriteTimeUtc.Ticks)|$name" }
  if ($Entry -is [IO.DirectoryInfo]) { return "D||$created||$name" }
  "F|$($Entry.Length)|$created|$($Entry.LastWriteTimeUtc.Ticks)|$name"
}

# The bytes a folder holds, its newest file write, ignored files included, and whether a folder in it
# could not be read, a repository stands below its root or a folder link is in it, in one walk that
# never follows a link. With -WithEntries also a line per entry, a folder before what is in it, or null
# when one could not be described.
function Get-FolderStats([string]$Path, [switch]$WithEntries) {
  $size = [long]0
  $newest = $null
  $unreadable = $false
  $holdsGit = $false
  $holdsFolderLink = $false
  $lines = if ($WithEntries) { , (New-Object 'System.Collections.Generic.List[string]') } else { $null }
  $pending = New-Object 'System.Collections.Generic.Stack[System.IO.DirectoryInfo]'
  $root = New-Object System.IO.DirectoryInfo $Path
  $pending.Push($root)
  while ($pending.Count -gt 0) {
    $folder = $pending.Pop()
    try { $entries = $folder.GetFileSystemInfos() } catch { $unreadable = $true; continue }
    foreach ($entry in $entries) {
      if ($entry.Name -eq '.git' -and $folder -ne $root) { $holdsGit = $true }
      # A bare repository has no .git.
      if ($entry.Name -eq 'HEAD' -and [IO.Directory]::Exists((Join-Path $folder.FullName 'objects')) -and [IO.Directory]::Exists((Join-Path $folder.FullName 'refs'))) {
        $holdsGit = $true
      }
      if ($null -ne $lines) {
        try { $lines.Add((Get-EntryLine $entry $Path)) } catch { $lines = $null }
      }
      if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        try { $isLink = Test-Link $entry } catch { $unreadable = $true; continue }
        if ($isLink) {
          if ($entry -is [IO.DirectoryInfo]) { $holdsFolderLink = $true }
          continue
        }
      }
      if ($entry -is [IO.DirectoryInfo]) { $pending.Push($entry); continue }
      $size += $entry.Length
      if ($null -eq $newest -or $entry.LastWriteTimeUtc -gt $newest) { $newest = $entry.LastWriteTimeUtc }
    }
  }
  [pscustomobject]@{ SizeBytes = $size; LastWriteUtc = $newest; Unreadable = $unreadable; HoldsGit = $holdsGit; HoldsFolderLink = $holdsFolderLink; Entries = $lines }
}

$heldOpenReason = 'Another program is using a file in it. Close that program and try again.'
$nestedReason = 'Another repository or worktree is inside it'

# Whether this git leaves alone what a folder link leads to: Git for Windows does from 2.54.0 on.
# https://github.com/git-for-windows/git/pull/6151
# A version that reads otherwise, a test build of 2.54.0 included, counts as one that does not.
$gitLeavesLinksAlone = $null
function Test-GitLeavesLinksAlone {
  if ($null -eq $script:gitLeavesLinksAlone) {
    $version = try { "$(& git --version)" } catch { '' }
    $script:gitLeavesLinksAlone = $version -match '^git version (\d+)\.(\d+)\.(\d+)\.windows\.\d+$' -and
      [version]"$($Matches[1]).$($Matches[2]).$($Matches[3])" -ge [version]'2.54.0'
  }
  $script:gitLeavesLinksAlone
}

function Get-FailureReason([string[]]$Output) {
  $text = ($Output -join ' ').Trim()
  if ($text -match 'Permission denied|being used|Invalid argument|Directory not empty|Device or resource busy') {
    return $heldOpenReason
  }
  "git could not remove it: $text"
}

$recordHeader = 'clear-gitworktrees removal 1'

function Get-RecordFolder([string]$CommonDir) { Join-Path $CommonDir 'clear-gitworktrees' }

function Get-RecordFile([string]$CommonDir, [string]$WtPath) {
  $sha = [Security.Cryptography.SHA256]::Create()
  try { $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($WtPath.ToUpperInvariant())) } finally { $sha.Dispose() }
  Join-Path (Get-RecordFolder $CommonDir) "$([BitConverter]::ToString($hash) -replace '-', '').txt"
}

# The switches of this call that widen what may go.
$widenedWith = @(if ($Force) { '-Force' }; if ($IncludeUnmerged) { '-IncludeUnmerged' })

function Remove-RecordFile([string]$File) {
  try { [IO.File]::Delete($File) } catch { Write-Problem "The note of a removal could not be deleted: $($_.Exception.Message)" }
}

# Notes a worktree this script is about to remove. Without a note the removal still runs, but what it
# may leave behind then stays.
function Save-RemovalRecord([string]$CommonDir, [string]$WtPath, [string]$Branch, [DateTime]$Started, $Entries) {
  $file = Get-RecordFile $CommonDir $WtPath
  try {
    # First, so a note of an earlier removal never stands for this one.
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    if ($null -eq $Entries) { return }
    $gitDir = Get-NormalizedPath ([IO.File]::ReadAllText((Join-Path $WtPath '.git')) -replace '^gitdir:\s*', '').Trim()
    $created = (New-Object System.IO.DirectoryInfo $WtPath).CreationTimeUtc.Ticks
    $lines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($line in @($recordHeader, $WtPath, $Branch, $gitDir, "$($Started.Ticks)", "$created", ($widenedWith -join ' '), "$($Entries.Count)")) { $lines.Add($line) }
    $lines.AddRange($Entries)
    [void][IO.Directory]::CreateDirectory((Get-RecordFolder $CommonDir))
    [IO.File]::WriteAllLines($file, $lines)
  } catch {
    Write-Problem "The removal of $WtPath could not be noted: $($_.Exception.Message)"
  }
}

# A note this script wrote in full for a worktree of this repository; nothing for any other file.
function Read-RemovalRecord([string]$File, [string]$CommonDir, [string]$AdminRoot) {
  try {
    $lines = [IO.File]::ReadAllLines($File)
    if ($lines.Count -lt 8 -or $lines[0] -cne $recordHeader -or $lines.Count -ne 8 + [int]$lines[7]) { return }
    if ((Get-RecordFile $CommonDir $lines[1]) -ne $File) { return }
    # A copied repository holds the original's notes too.
    if (-not $lines[3].StartsWith($AdminRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { return }
    $entries = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    for ($i = 8; $i -lt $lines.Count; $i++) { [void]$entries.Add($lines[$i]) }
    [pscustomobject]@{
      File         = $File
      Worktree     = $lines[1]
      Branch       = $lines[2]
      GitDir       = $lines[3]
      StartedTicks = [long]$lines[4]
      CreatedTicks = [long]$lines[5]
      WidenedWith  = @($lines[6] -split ' ' | Where-Object { $_ })
      Entries      = $entries
    }
  } catch {
    Write-Problem "The note of an earlier removal could not be read: $($_.Exception.Message)"
  }
}

# Every worktree the repositories list, read from their files, so one git refuses to open counts too.
# Complete is false when one could not be read.
function Get-ListedWorktrees([string[]]$Repos) {
  $paths = @()
  $complete = $true
  foreach ($repo in $Repos) {
    try {
      foreach ($admin in (New-Object System.IO.DirectoryInfo (Join-Path $repo '.git')).GetDirectories('worktrees')) {
        foreach ($entry in $admin.GetDirectories()) {
          foreach ($file in $entry.GetFiles('gitdir')) {
            $gitFile = [IO.File]::ReadAllText($file.FullName).Trim()
            if (-not [IO.Path]::IsPathRooted($gitFile)) { $gitFile = Join-Path $entry.FullName $gitFile }
            $paths += [IO.Path]::GetDirectoryName((Get-NormalizedPath $gitFile))
          }
        }
      }
    } catch { $complete = $false }
  }
  [pscustomobject]@{ Paths = $paths; Complete = $complete }
}

# Why what an earlier removal left behind must stay; nothing when it may go. In doubt it stays.
function Get-LeftoverKeepReason($Record, $Stats, $Listed) {
  $path = $Record.Worktree
  $folder = New-Object System.IO.DirectoryInfo $path
  $isLink = try { Test-Link $folder } catch { $true }
  if ($isLink -or $folder.CreationTimeUtc.Ticks -ne $Record.CreatedTicks) {
    return 'The folder was made again after its removal started'
  }

  $missing = @($Record.WidenedWith | Where-Object { $widenedWith -notcontains $_ })
  if ($missing.Count -gt 0) { return "Its removal was started with $($missing -join ' and ')" }

  if ($Listed.Paths -contains $path) { return 'Belongs to another repository' }
  if ($Stats.HoldsGit -or @($Listed.Paths | Where-Object { "$_".StartsWith($path + '\', [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) {
    return $nestedReason
  }
  if (-not $Listed.Complete) { return 'Not every repository could be asked whether it is a worktree' }

  if ($Stats.Unreadable -or $null -eq $Stats.Entries) { return 'A folder in it cannot be read' }

  $gitFile = Join-Path $path '.git'
  if ([IO.Directory]::Exists($gitFile)) { return 'Belongs to another repository' }
  if ([IO.File]::Exists($gitFile)) {
    try { $target = Get-NormalizedPath ([IO.File]::ReadAllText($gitFile) -replace '^gitdir:\s*', '').Trim() } catch { return 'Its .git file cannot be read' }
    if ($target -ne $Record.GitDir -or [IO.Directory]::Exists($target)) { return 'Belongs to another repository' }
  }

  foreach ($line in $Stats.Entries) {
    $fields = $line.Split('|')
    if (-not $Record.Entries.Contains($line) -or [long]$fields[2] -ge $Record.StartedTicks -or ($fields[3] -and [long]$fields[3] -ge $Record.StartedTicks)) {
      return 'A file in it is new or changed since its removal started'
    }
  }
}

# Deletes the checked entries one by one, never a whole folder at once, so a file that came or changed
# after the check stays, and a link goes without what it leads to. Returns the action and its reason.
function Remove-Leftover($Record, $Stats) {
  $changed = [pscustomobject]@{ Action = 'Kept'; Reason = 'A file in it is new or changed since its removal started' }
  $path = $Record.Worktree
  try {
    for ($i = $Stats.Entries.Count - 1; $i -ge -1; $i--) {
      $full = if ($i -ge 0) { Join-Path $path $Stats.Entries[$i].Split('|')[4] } else { $path }
      $attributes = [IO.File]::GetAttributes($full)
      $isFolder = [bool]($attributes -band [IO.FileAttributes]::Directory)
      if ($i -ge 0) {
        $entry = if ($isFolder) { New-Object System.IO.DirectoryInfo $full } else { New-Object System.IO.FileInfo $full }
        if ((Get-EntryLine $entry $path) -cne $Stats.Entries[$i]) { return $changed }
      }
      if ($attributes -band [IO.FileAttributes]::ReadOnly) {
        [IO.File]::SetAttributes($full, [IO.FileAttributes]([int]$attributes -band -bnot [int][IO.FileAttributes]::ReadOnly))
      }
      if ($isFolder) { [IO.Directory]::Delete($full, $false) } else { [IO.File]::Delete($full) }
    }
  } catch {
    $problem = $_.Exception.GetBaseException()
    # ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION.
    $held = @(0x80070020, 0x80070021) -contains $problem.HResult
    return [pscustomobject]@{ Action = 'Failed'; Reason = if ($held) { $heldOpenReason } else { "Windows could not remove it: $($problem.Message)" } }
  }
  Remove-RecordFile $Record.File
  [pscustomobject]@{ Action = 'Removed'; Reason = $null }
}

$rootPath = (Resolve-Path -LiteralPath $Root).Path
$wantedPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($path in $wanted) { [void]$wantedPaths.Add((Get-NormalizedPath $path.Trim())) }
$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)

$results = @()
$noteFolders = @()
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
  $commonPath = Get-NormalizedPath $commonDir.Output[0]
  $adminRoot = Join-Path $commonPath 'worktrees'
  $noteFolders += [pscustomobject]@{ Repo = $repo; CommonDir = $commonPath; AdminRoot = $adminRoot }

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

    $started = [DateTime]::UtcNow
    $verdict = Get-Verdict $repo $wt $wtPath $adminRoot $defaultBranch
    $stats = Get-FolderStats $wtPath -WithEntries:$removeMode
    if ($stats.Unreadable) {
      # Before the verdict's own reason: git's warning about such a folder reads there as open changes.
      $verdict.Removable = $false
      $verdict.Reason = 'A folder in it cannot be read'
    } elseif ($verdict.Removable -and $stats.HoldsGit) {
      # git does not show an ignored one, and deletes it with the folder. -Force does not take it either.
      $verdict.Removable = $false
      $verdict.Reason = $nestedReason
    } elseif ($verdict.Removable -and $stats.HoldsFolderLink -and -not (Test-GitLeavesLinksAlone)) {
      $verdict.Removable = $false
      $verdict.Reason = 'A folder link is inside it, and this Git may delete what it leads to. Update Git to 2.54.0 or later, then try again.'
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
      $removeArgs = $showUntracked + @('worktree', 'remove', $wtPath)
      if ($Force) { $removeArgs += @('--force', '--force') }
      Save-RemovalRecord $commonPath $wtPath $branch $started $stats.Entries
      $remove = Invoke-Git $repo $removeArgs
      # Gone, or refused by git before it deleted anything: there is nothing left behind to note.
      $listsIt = @(Get-Worktrees $repo | Where-Object { (Get-NormalizedPath $_.Path) -eq $wtPath }).Count -gt 0
      # git takes no folder link, and still says it removed the worktree while the folders above one stay.
      $folderStays = $remove.ExitCode -eq 0 -and [IO.Directory]::Exists($wtPath)
      if (($remove.ExitCode -eq 0 -and -not $folderStays) -or $listsIt) {
        Remove-RecordFile (Get-RecordFile $commonPath $wtPath)
      }
      if ($remove.ExitCode -eq 0) {
        $action = 'Removed'
        $reason = $null
        if ($folderStays) {
          $record = Read-RemovalRecord (Get-RecordFile $commonPath $wtPath) $commonPath $adminRoot
          if (-not $record) {
            $action = 'Failed'
            $reason = 'Git left a part of the folder behind'
          } else {
            $left = Get-FolderStats $wtPath -WithEntries
            $reason = Get-LeftoverKeepReason $record $left (Get-ListedWorktrees $repos)
            if ($reason) { $action = 'Kept' } else {
              $outcome = Remove-Leftover $record $left
              $action = $outcome.Action
              $reason = $outcome.Reason
            }
          }
        }
        $isDefault = $defaultBranch -and ($defaultBranch -replace '^origin/', '') -eq $wt.Branch
        if ($action -eq 'Removed' -and $DeleteBranch -and $wt.Branch -and -not $isDefault) {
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

# What earlier removals left behind.
$listed = $null
foreach ($noted in $noteFolders) {
  $files = @(Get-ChildItem -LiteralPath (Get-RecordFolder $noted.CommonDir) -Filter '*.txt' -File -ErrorAction SilentlyContinue)
  foreach ($file in $files) {
    $record = Read-RemovalRecord $file.FullName $noted.CommonDir $noted.AdminRoot
    if (-not $record -or $seen.Contains($record.Worktree)) { continue }
    if ($removeMode -and -not $wantedPaths.Contains($record.Worktree)) { continue }
    if (-not (Test-Path -LiteralPath $record.Worktree -PathType Container)) { continue }
    [void]$seen.Add($record.Worktree)

    if (-not $listed) { $listed = Get-ListedWorktrees $repos }
    $stats = Get-FolderStats $record.Worktree -WithEntries
    $keepReason = Get-LeftoverKeepReason $record $stats $listed

    if (-not $removeMode) {
      $results += [pscustomobject]@{
        repository   = $noted.Repo
        worktree     = $record.Worktree
        branch       = $record.Branch
        verdict      = if ($keepReason) { 'keep' } else { 'removable' }
        reason       = if ($keepReason) { $keepReason } else { 'An earlier removal did not finish' }
        sizeBytes    = $stats.SizeBytes
        lastWriteUtc = if ($null -ne $stats.LastWriteUtc) { $stats.LastWriteUtc.ToString('o') } else { $null }
      }
      continue
    }

    $action = 'Kept'
    $reason = $keepReason
    $inUse = $false
    if (-not $keepReason) {
      if ($null -ne $inUseCutOff -and $null -ne $stats.LastWriteUtc -and $stats.LastWriteUtc -ge $inUseCutOff) {
        $inUse = $true
        $reason = "A file in it was written since $($inUseCutOff.ToString('u'))"
      } elseif ($PSCmdlet.ShouldProcess($record.Worktree, 'Remove what an earlier removal left behind')) {
        $outcome = Remove-Leftover $record $stats
        $action = $outcome.Action
        $reason = $outcome.Reason
      } else { $action = 'Would remove' }
    }

    Write-Line "  $action $($record.Worktree)$(if ($reason) { " ($reason)" })"
    $results += [pscustomobject]@{ repository = $noted.Repo; worktree = $record.Worktree; branch = $record.Branch; action = $action; reason = $reason; inUse = $inUse }
  }
}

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
