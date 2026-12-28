<#
.SYNOPSIS
    Writes a solution filter holding one shard's share of the test projects.

.DESCRIPTION
    The pull request run tests on several runners at once. This deals every test project of
    Backlog.WithoutAppHeads.slnf over the shards, longest first, each to the shard with the least
    work so far. The deal is the same for every shard number, so the shards together hold every
    test project exactly once, and a project added to the filter is dealt without an edit here.

    $seconds holds what a project's tests take on a pull request runner. It only balances the
    shards: a stale figure makes one shard slower and never leaves a test out.

.PARAMETER Shard
    The shard to write, counted from 1.

.PARAMETER Shards
    How many shards there are.

.PARAMETER OutputPath
    The filter to write. It must sit in the repository root, because a filter names its projects
    relative to the solution beside it.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [int] $Shard,
    [Parameter(Mandatory)] [int] $Shards,
    [Parameter(Mandatory)] [string] $OutputPath
)

$ErrorActionPreference = 'Stop'

if ($Shard -lt 1 -or $Shard -gt $Shards) { throw "Shard $Shard is not one of 1 to $Shards." }

# From the TRX files of a serial pull request run with coverage; a project not listed took under 10.
$seconds = @{
    'Backlog.Modules.Work.UnitTests'              = 234
    'Backlog.Desktop.UI.UnitTests'                = 201
    'Backlog.Sync.Api.UnitTests'                  = 162
    'Backlog.HostComposition.UnitTests'           = 99
    'Backlog.ArchitectureTests'                   = 91
    'Backlog.Modules.DevPc.UnitTests'             = 64
    'Backlog.Modules.Devbook.UnitTests'           = 60
    'Backlog.UI.Components.UnitTests'             = 55
    'Backlog.Infrastructure.Sqlite.UnitTests'     = 33
    'Backlog.Modules.Sessions.UnitTests'          = 32
    'Backlog.Infrastructure.GitHub.UnitTests'     = 26
    'Backlog.Mobile.UI.UnitTests'                 = 22
    'Backlog.Modules.Events.UnitTests'            = 20
    'Backlog.Modules.Factory.UnitTests'           = 18
    'Backlog.Modules.Sync.Adapters.UnitTests'     = 18
    'Backlog.Channel.Mcp.UnitTests'               = 14
    'Backlog.Infrastructure.FileSystem.UnitTests' = 14
    'Backlog.Modules.Inbox.UnitTests'             = 13
    'Backlog.Modules.Notifications.UnitTests'     = 11
    'Backlog.Modules.Brain.UnitTests'             = 10
}
$unlisted = 5

$root = Split-Path -Parent $PSScriptRoot
$filter = Get-Content (Join-Path $root 'Backlog.WithoutAppHeads.slnf') -Raw | ConvertFrom-Json
$tests = foreach ($project in $filter.solution.projects | Where-Object { $_ -like 'tests\*' }) {
    $name = ($project -split '\\')[-1] -replace '\.csproj$'
    [pscustomobject]@{ Path = $project; Seconds = $seconds.ContainsKey($name) ? $seconds[$name] : $unlisted }
}
if (-not $tests) { throw 'Backlog.WithoutAppHeads.slnf lists no test project.' }

$load = [int[]]::new($Shards)
$mine = foreach ($test in $tests | Sort-Object @{ Expression = 'Seconds'; Descending = $true }, Path) {
    $lightest = [Array]::IndexOf($load, ($load | Measure-Object -Minimum).Minimum -as [int])
    $load[$lightest] += $test.Seconds
    if ($lightest -eq $Shard - 1) { $test.Path }
}
if (-not $mine) { throw "Shard $Shard of $Shards holds no test project." }

[ordered]@{ solution = [ordered]@{ path = $filter.solution.path; projects = @($mine) } } |
    ConvertTo-Json -Depth 4 | Set-Content $OutputPath

Write-Host "Shard $Shard of ${Shards}: $(@($mine).Count) test projects, about $($load[$Shard - 1]) seconds."
$mine | ForEach-Object { Write-Host "  $_" }
