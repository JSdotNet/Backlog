<#
.SYNOPSIS
    Installs and updates my Copilot CLI and Claude Code plugins, the shared .NET MCP servers, and
    the shared npm CLI tools.

.DESCRIPTION
    Driven by the repository's tool list, .tools/ai-tools.json beside this scripts folder. Every plugin and MCP server entry may declare a 'hosts' array
    ('copilot', 'claude', 'herdr'); entries without one apply to every host. A plugin's 'enabled' is a
    boolean, or an array of host names it is enabled on: a host it targets but is not listed for
    treats it as disabled and uninstalls it.

    'herdr' is Claude Code under the accounts herdr starts it with, apart from the 'claude' host's
    ~/.claude. They are this PC's, so the list never names them; the parameters do:
    -HerdrConfigDir is the Claude config folder whose settings.json and plugins the accounts link
    to, and gets the marketplaces, plugins and permissions; -HerdrAccounts are the accounts' own
    config folders, each of which gets the MCP servers, because Claude keeps those in the
    .claude.json that also holds the login. Everything
    said about Claude below holds for herdr too. A folder that does not exist is skipped, so a
    machine without herdr runs the same config.

    Copilot plugins install through the 'copilot' (or 'gh copilot') CLI. Two entry kinds are
    Copilot-only mechanisms and are skipped for Claude: 'repository-skills' copies flat skill
    files into ~/.copilot/skills, and 'repository-canvases' copies canvas extensions into
    ~/.copilot/extensions.

    Claude plugins install at user scope from the marketplaces listed under 'claude.marketplaces'.
    A plugin resolves to '<claudeName ?? name>@<claudeMarketplace ?? first marketplace>'. A
    marketplace source is an HTTPS git URL, not the 'owner/repo' shorthand: Claude refreshes a
    shorthand marketplace by cloning over SSH, which fails without an SSH key. A marketplace
    already registered under the same name but from a different source (the repository was
    renamed or moved, or the source changed form) is removed and re-added from the configured
    source. A
    marketplace entry may list 'previousNames': a marketplace still registered under one of them
    is removed, and every plugin still installed from it is uninstalled before the configured
    plugins are reconciled, so the same plugins come back under the new name. The CLI
    is taken from PATH, falling back to the copy the Claude desktop app ships under
    %APPDATA%\Claude\claude-code\<version>\claude.exe.

    Claude keeps an installed plugin as a copy under ~\.claude\plugins\cache\<marketplace>\<plugin>\
    <version>, and 'claude plugin update' only compares version numbers, so a plugin whose content
    changed without a version bump would keep serving the stale copy. Before every update the
    cached copy of the user-scope install is deleted; the update then re-materializes it from the
    freshly updated marketplace, so the copy on disk always matches the marketplace. The copy is
    renamed before it is deleted: while a process holds a file in it, the rename fails and the
    complete stale copy is kept, instead of a delete stopping halfway through. The cache
    directory left behind by a marketplace's 'previousNames' is deleted as well.

    After the configured plugins are reconciled, every project- or local-scope install of a plugin
    that is also installed at user scope is uninstalled, so a repository never loads a second copy
    of a user-level plugin. The uninstall runs from the recorded project directory and removes the
    plugin from that repository's .claude/settings.json (or settings.local.json); a directory that
    no longer exists (a removed worktree) is created for the uninstall and deleted again.

    A Claude plugin entry may carry 'claudePermissions' with 'allow' and 'deny' arrays of
    permission rules. Once the plugin is installed or updated and enabled for Claude, the rules
    missing from 'permissions.allow' and 'permissions.deny' in ~\.claude\settings.json (under
    CLAUDE_CONFIG_DIR when set) are appended. Rules already there, the user's own included, are
    kept in their order and never removed, so disabling the plugin leaves its rules in place; every
    other key in the file is kept as written. The merge needs PowerShell 7 and is skipped on
    Windows PowerShell.

    A plugin that disappears from its repository stays in the config as an 'enabled: false' entry
    (source optional) so the stale install is uninstalled on both hosts; drop the entry once it has
    run on every machine.

    MCP servers with a 'packageId' are installed once as global .NET tools (both hosts share them).
    An entry with a 'claude' section is additionally registered at user scope: a 'command' as a
    stdio server via 'claude mcp add', a 'url' as an HTTP server via 'claude mcp add-json', with an
    optional 'headersHelper' command that prints the request headers. An entry without a
    'packageId' is only registered: an HTTP server runs elsewhere (for Backlog, inside the desktop
    app), and a 'dnx' command (for app-defaults) runs the NuGet package on demand. An HTTP entry is
    re-registered whenever its url or headersHelper differs from the user-scope entry in
    ~/.claude.json.

    Entries under 'cliTools' are shared by both hosts and run with every -Target. One with an
    'npmPackage' is a global npm package (e.g. the OpenSpec CLI and the Playwright CLI), installed
    or updated to '@latest'; it needs 'npm' on PATH. One with a 'dotnetTool' is a global .NET tool,
    installed or updated to the latest stable version; it needs 'dotnet' on PATH. Either kind is
    uninstalled when disabled. One with a 'command' updates itself (e.g. the native Aspire CLI
    under ~\.aspire\bin): the command is run with 'updateArgs' when it exists, and 'installScript'
    is downloaded and run when it does not; a disabled one is left alone.

    Before anything is installed, processes that hold locks on the files being replaced are closed:
    running MCP server executables (anything under %USERPROFILE%\.dotnet\tools plus the commands
    named in the config) and the Copilot and Claude host processes. The current process and its
    parents are never stopped. Use -SkipProcessShutdown to leave running processes alone.

.EXAMPLE
    .\install-or-update-my-ai-tools.ps1

.EXAMPLE
    .\install-or-update-my-ai-tools.ps1 -Target Claude -ContinueOnError

.EXAMPLE
    .\install-or-update-my-ai-tools.ps1 -Target Herdr -HerdrConfigDir D:\.herdr\shared -HerdrAccounts D:\.herdr\first, D:\.herdr\second

.PARAMETER Target
    The host to update. 'Both', the default, is every host: Copilot, Claude and herdr.

.PARAMETER ConfigPath
    The tool list. Defaults to the repository's .tools/ai-tools.json.

.PARAMETER HerdrConfigDir
    The Claude config folder herdr's accounts share. Without it herdr is skipped.

.PARAMETER HerdrAccounts
    The config folder of each herdr account. A folder that does not exist is skipped.
#>
[CmdletBinding()]
param(
    [string]$ConfigPath = (Join-Path $PSScriptRoot '..\ai-tools.json'),

    [ValidateSet('Both', 'Copilot', 'Claude', 'Herdr')]
    [string]$Target = 'Both',

    [switch]$ContinueOnError,

    [switch]$SkipProcessShutdown,

    [string]$HerdrConfigDir = '',

    [string[]]$HerdrAccounts = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Windows PowerShell can hang on its first JSON call, where System.Web starts its performance counters;
# with webengine4.dll loaded first it does not.
# Each script holds this itself, because the Dev PCs app copies them one by one.
if ($PSVersionTable.PSVersion.Major -lt 6) {
    Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
    [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
}

$script:DefaultHosts = @('copilot', 'claude', 'herdr')

function Get-ConfigArray {
    param([object]$Value)

    if ($null -eq $Value) {
        return @()
    }

    if ($Value -is [System.Array]) {
        return $Value
    }

    return @($Value)
}

function Get-ObjectPropertyValue {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Object,

        [Parameter(Mandatory = $true)]
        [string]$Name,

        [object]$Default = $null
    )

    if ($null -eq $Object) {
        return $Default
    }

    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $Default
    }

    return $property.Value
}

function Get-EntryHosts {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Entry
    )

    $configured = Get-ObjectPropertyValue -Object $Entry -Name 'hosts' -Default $null
    if ($null -eq $configured) {
        return $script:DefaultHosts
    }

    $names = @()
    foreach ($value in (Get-ConfigArray -Value $configured)) {
        $text = ([string]$value).Trim().ToLowerInvariant()
        if (-not [string]::IsNullOrWhiteSpace($text)) {
            $names += $text
        }
    }

    if (@($names).Count -eq 0) {
        return $script:DefaultHosts
    }

    return $names
}

function Get-EntryEnabled {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Entry,

        [Parameter(Mandatory = $true)]
        [string]$HostName
    )

    $configured = Get-ObjectPropertyValue -Object $Entry -Name 'enabled' -Default $false
    if ($null -eq $configured) {
        return $false
    }

    if ($configured -is [bool]) {
        return $configured
    }

    if ($configured -is [string]) {
        return ([string]$configured).Trim().ToLowerInvariant() -eq $HostName.ToLowerInvariant()
    }

    foreach ($value in (Get-ConfigArray -Value $configured)) {
        if (([string]$value).Trim().ToLowerInvariant() -eq $HostName.ToLowerInvariant()) {
            return $true
        }
    }

    return $false
}

function Test-EntryTargetsHost {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Entry,

        [Parameter(Mandatory = $true)]
        [string]$HostName
    )

    return ((Get-EntryHosts -Entry $Entry) -contains $HostName.ToLowerInvariant())
}

function Resolve-ConfiguredPath {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path
    )

    $expandedPath = [Environment]::ExpandEnvironmentVariables($Path)
    if ($expandedPath.StartsWith('~')) {
        $expandedPath = Join-Path $HOME $expandedPath.Substring(1).TrimStart('\\', '/')
    }

    return $expandedPath
}

function Resolve-HerdrFolder {
    param(
        [AllowEmptyString()]
        [string]$Path = ''
    )

    # Empty for a folder this machine does not have: a Claude config folder is never created here,
    # since one made by accident would be a second Claude with no login.
    if ([string]::IsNullOrWhiteSpace($Path)) {
        return ''
    }

    $resolved = Resolve-ConfiguredPath -Path $Path
    if (Test-Path -LiteralPath $resolved -PathType Container) {
        return $resolved
    }

    Write-Host "herdr folder '$resolved' does not exist on this machine; skipping it."
    return ''
}

function Test-HasDuplicateMcpServerPackageIds {
    param(
        [Parameter(Mandatory = $true)]
        [object[]]$Servers
    )

    $seen = @{}
    $duplicates = @()

    foreach ($server in $Servers) {
        $packageId = [string](Get-ObjectPropertyValue -Object $server -Name 'packageId' -Default '')
        if ([string]::IsNullOrWhiteSpace($packageId)) {
            continue
        }

        $key = $packageId.ToLowerInvariant()
        if ($seen.ContainsKey($key)) {
            $duplicates += $packageId
            continue
        }

        $seen[$key] = $true
    }

    if (@($duplicates).Count -eq 0) {
        return @()
    }

    return ($duplicates | Sort-Object -Unique)
}

function Get-CopilotCli {
    $copilotBat = Get-Command 'copilot.bat' -ErrorAction SilentlyContinue
    if ($copilotBat) {
        return @{
            Command = [string]$copilotBat.Path
            Prefix  = @()
        }
    }

    if (Get-Command copilot -ErrorAction SilentlyContinue) {
        $copilotCommand = Get-Command copilot -ErrorAction SilentlyContinue
        $copilotPath = [string]$copilotCommand.Path

        if ($copilotPath -and $copilotPath.EndsWith('.ps1', [System.StringComparison]::OrdinalIgnoreCase)) {
            $batPath = [System.IO.Path]::ChangeExtension($copilotPath, '.bat')
            if (Test-Path -LiteralPath $batPath -PathType Leaf) {
                return @{
                    Command = $batPath
                    Prefix  = @()
                }
            }
        }

        return @{
            Command = $copilotCommand.Name
            Prefix  = @()
        }
    }

    if (Get-Command gh -ErrorAction SilentlyContinue) {
        # Recent gh versions only forward 'gh copilot' to the standalone Copilot CLI, which may be absent.
        # Under 'Stop', redirected stderr from a native command throws, so probe with 'Continue'.
        $ErrorActionPreference = 'Continue'
        $PSNativeCommandUseErrorActionPreference = $false
        & gh copilot --version *> $null
        $probeExitCode = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($probeExitCode -ne 0) {
            return $null
        }

        return @{
            Command = 'gh'
            Prefix  = @('copilot')
        }
    }

    return $null
}

function Get-ClaudeCli {
    foreach ($candidate in @('claude.cmd', 'claude.exe', 'claude')) {
        $command = Get-Command $candidate -ErrorAction SilentlyContinue
        if ($command) {
            $path = [string]$command.Path
            if ([string]::IsNullOrWhiteSpace($path)) {
                $path = [string]$command.Name
            }

            return @{ Command = $path }
        }
    }

    # The Claude desktop app ships the CLI without putting it on PATH.
    $bundledRoot = Join-Path $env:APPDATA 'Claude\claude-code'
    if (Test-Path -LiteralPath $bundledRoot -PathType Container) {
        $versionDirs = Get-ChildItem -LiteralPath $bundledRoot -Directory |
            Sort-Object -Property @{ Expression = {
                    $parsed = [version]'0.0.0'
                    if ([version]::TryParse($_.Name, [ref]$parsed)) { $parsed } else { [version]'0.0.0' }
                }
            } -Descending

        foreach ($versionDir in $versionDirs) {
            $exePath = Join-Path $versionDir.FullName 'claude.exe'
            if (Test-Path -LiteralPath $exePath -PathType Leaf) {
                return @{ Command = $exePath }
            }
        }
    }

    return $null
}

function Invoke-CopilotPluginCommand {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    $fullArgs = @($Cli.Prefix) + $Arguments
    & $Cli.Command @fullArgs | Out-Host
    return ($LASTEXITCODE -eq 0)
}

function Invoke-ClaudeCommand {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    # Keep native command stderr as command output so we can rely on exit codes. Out-Host shows
    # the output instead of returning it: returned beside $false it would read as success.
    $PSNativeCommandUseErrorActionPreference = $false
    & $Cli.Command @Arguments | Out-Host
    return ($LASTEXITCODE -eq 0)
}

function Invoke-DotNetCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    & dotnet @Arguments | Out-Host
    return ($LASTEXITCODE -eq 0)
}

function Invoke-GitCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    & git @Arguments | Out-Host
    return ($LASTEXITCODE -eq 0)
}

function Ensure-RepositoryPluginSource {
    param(
        [Parameter(Mandatory = $true)]
        [string]$PluginName,

        [Parameter(Mandatory = $true)]
        [string]$Source,

        [Parameter(Mandatory = $true)]
        [string]$RepoPath
    )

    $repoSpec = ($Source -split ':', 2)[0].Trim()
    if ([string]::IsNullOrWhiteSpace($repoSpec)) {
        throw "Repository-skills plugin '$PluginName' is missing a GitHub repository source."
    }

    $repoUrl = "https://github.com/$repoSpec.git"
    $repoParent = Split-Path -Path $RepoPath -Parent
    if (-not [string]::IsNullOrWhiteSpace($repoParent) -and -not (Test-Path -LiteralPath $repoParent -PathType Container)) {
        New-Item -ItemType Directory -Path $repoParent -Force | Out-Null
    }

    if (Test-Path -LiteralPath $RepoPath -PathType Container) {
        $gitDir = Join-Path $RepoPath '.git'
        if (-not (Test-Path -LiteralPath $gitDir -PathType Container)) {
            throw "Repository-skills repoPath exists but is not a git repository: $RepoPath"
        }

        $currentUrl = [string](& git -C $RepoPath remote get-url origin 2>$null)
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($currentUrl) -and $currentUrl.Trim() -ne $repoUrl) {
            Write-Host "  Re-pointing repository source: $($currentUrl.Trim()) -> $repoUrl"
            if (-not (Invoke-GitCommand -Arguments @('-C', $RepoPath, 'remote', 'set-url', 'origin', $repoUrl))) {
                throw "Failed to re-point repository source: $repoSpec"
            }
        }

        Write-Host "  Refreshing repository source: $repoSpec"
        if (-not (Invoke-GitCommand -Arguments @('-C', $RepoPath, 'pull', '--ff-only'))) {
            throw "Failed to refresh repository source: $repoSpec"
        }

        return
    }

    Write-Host "  Cloning repository source: $repoSpec"
    if (-not (Invoke-GitCommand -Arguments @('clone', '--depth', '1', $repoUrl, $RepoPath))) {
        throw "Failed to clone repository source: $repoSpec"
    }
}

function Get-InstalledCopilotPlugins {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $fullArgs = @($Cli.Prefix) + @('plugin', 'list')
    $output = & $Cli.Command @fullArgs

    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to list installed Copilot plugins.'
    }

    $installed = @{}
    foreach ($line in $output) {
        $trimmed = ($line -replace '^[\s•\-\*]+', '').Trim()
        if ($trimmed -match '^([A-Za-z0-9][A-Za-z0-9\-]*)\s+\(v') {
            $installed[$matches[1].ToLowerInvariant()] = $true
        }
    }

    return $installed
}

function Get-CopilotPluginVersions {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $fullArgs = @($Cli.Prefix) + @('plugin', 'list')
    $output = & $Cli.Command @fullArgs 2>$null

    $versions = @{}
    foreach ($line in $output) {
        $trimmed = ($line -replace '^[\s•\-\*]+', '').Trim()
        if ($trimmed -match '^([A-Za-z0-9][A-Za-z0-9\-]*)(?:@\S+)?\s+\(v([^)\s]+)\)') {
            $versions[$matches[1].ToLowerInvariant()] = $matches[2]
        }
    }

    return $versions
}

function Get-DotNetToolVersions {
    $output = & dotnet tool list --global 2>$null

    $versions = @{}
    foreach ($line in $output) {
        if ($line.Trim() -match '^([A-Za-z0-9\.\-_]+)\s{2,}(\S+)') {
            $packageId = $matches[1]
            if ($packageId -ne 'Package' -and $packageId -notmatch '^-+$') {
                $versions[$packageId.ToLowerInvariant()] = $matches[2]
            }
        }
    }

    return $versions
}

function Get-RepositoryVersion {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Plugin
    )

    $repoPath = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'repoPath' -Default '')
    if ([string]::IsNullOrWhiteSpace($repoPath)) {
        return ''
    }

    $repoPath = Resolve-ConfiguredPath -Path $repoPath
    if (-not (Test-Path -LiteralPath (Join-Path $repoPath '.git') -PathType Container)) {
        return ''
    }

    $sha = [string](& git -C $repoPath rev-parse --short HEAD 2>$null)
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($sha)) {
        return ''
    }

    return "git $($sha.Trim())"
}

function Get-InstalledDotNetTools {
    $output = & dotnet tool list --global

    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to list global .NET tools.'
    }

    $installed = @{}
    foreach ($line in $output) {
        $trimmed = $line.Trim()
        if ($trimmed -match '^([A-Za-z0-9\.\-_]+)\s{2,}') {
            $packageId = $matches[1]
            if ($packageId -ne 'Package' -and $packageId -ne '---') {
                $installed[$packageId.ToLowerInvariant()] = $true
            }
        }
    }

    return $installed
}

function InstallOrUpdate-CopilotPlugin {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [hashtable]$InstalledPlugins,

        [Parameter(Mandatory = $true)]
        [object]$Plugin
    )

    $name = [string]$Plugin.name
    $kind = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'kind' -Default '')
    $source = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'source' -Default '')
    $enabled = Get-EntryEnabled -Entry $Plugin -HostName 'copilot'
    $key = $name.ToLowerInvariant()

    if ([string]::IsNullOrWhiteSpace($name)) {
        throw 'Plugin entry is missing name.'
    }

    Write-Host ''
    Write-Host "=== Copilot plugin: $name ==="

    if ($kind -eq 'repository-skills') {
        return InstallOrUpdate-RepositorySkills -Plugin $Plugin
    }

    if ($kind -eq 'repository-canvases') {
        return InstallOrUpdate-RepositoryCanvases -Plugin $Plugin
    }

    if (-not $enabled) {
        if (-not $InstalledPlugins.ContainsKey($key)) {
            return 'already absent'
        }

        if (Invoke-CopilotPluginCommand -Cli $Cli -Arguments @('plugin', 'uninstall', $name)) {
            $InstalledPlugins.Remove($key) | Out-Null
            return 'uninstalled'
        }

        return 'failed'
    }

    if ($InstalledPlugins.ContainsKey($key)) {
        if (Invoke-CopilotPluginCommand -Cli $Cli -Arguments @('plugin', 'update', $name)) {
            return 'updated'
        }

        return 'failed'
    }

    if ([string]::IsNullOrWhiteSpace($source)) {
        throw "Enabled plugin '$name' is missing source."
    }

    if (Invoke-CopilotPluginCommand -Cli $Cli -Arguments @('plugin', 'install', $source)) {
        $InstalledPlugins[$key] = $true
        return 'installed'
    }

    return 'failed'
}

function InstallOrUpdate-RepositoryCanvases {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Plugin
    )

    $name = [string]$Plugin.name
    $enabled = Get-EntryEnabled -Entry $Plugin -HostName 'copilot'
    $source = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'source' -Default '')
    $repoPath = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'repoPath' -Default '')
    $extensionsPath = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'extensionsPath' -Default '')

    if ([string]::IsNullOrWhiteSpace($repoPath)) {
        throw "Repository-canvases plugin '$name' is missing repoPath."
    }

    $repoPath = Resolve-ConfiguredPath -Path $repoPath

    if ([string]::IsNullOrWhiteSpace($extensionsPath)) {
        $extensionsPath = 'extensions'
    }

    $sourceExtensionsDir = Join-Path $repoPath $extensionsPath
    $targetExtensionsDir = Join-Path (Join-Path $env:USERPROFILE '.copilot') 'extensions'

    if (-not $enabled) {
        if (-not (Test-Path -LiteralPath $targetExtensionsDir -PathType Container)) {
            return 'already absent'
        }

        if (-not (Test-Path -LiteralPath $sourceExtensionsDir -PathType Container)) {
            return 'already absent'
        }

        $removedCount = 0
        $sourceExtensionDirs = Get-ChildItem -LiteralPath $sourceExtensionsDir -Directory
        foreach ($sourceExtensionDir in $sourceExtensionDirs) {
            $targetExtensionDir = Join-Path $targetExtensionsDir $sourceExtensionDir.Name
            if (Test-Path -LiteralPath $targetExtensionDir -PathType Container) {
                Remove-Item -LiteralPath $targetExtensionDir -Recurse -Force
                $removedCount += 1
            }
        }

        if ($removedCount -eq 0) {
            return 'already absent'
        }

        return "removed canvases ($removedCount)"
    }

    if (-not (Test-Path -LiteralPath $sourceExtensionsDir -PathType Container)) {
        Ensure-RepositoryPluginSource -PluginName $name -Source $source -RepoPath $repoPath
    }

    if (-not (Test-Path -LiteralPath $sourceExtensionsDir -PathType Container)) {
        throw "Repository-canvases source directory not found: $sourceExtensionsDir"
    }

    if (-not (Test-Path -LiteralPath $targetExtensionsDir -PathType Container)) {
        New-Item -ItemType Directory -Path $targetExtensionsDir -Force | Out-Null
    }

    $copiedCount = 0
    $sourceExtensionDirs = Get-ChildItem -LiteralPath $sourceExtensionsDir -Directory
    foreach ($sourceExtensionDir in $sourceExtensionDirs) {
        $targetExtensionDir = Join-Path $targetExtensionsDir $sourceExtensionDir.Name
        Copy-Item -LiteralPath $sourceExtensionDir.FullName -Destination $targetExtensionDir -Recurse -Force
        $copiedCount += 1
    }

    if ($copiedCount -eq 0) {
        return 'no canvases found'
    }

    return "synced canvases ($copiedCount)"
}

function InstallOrUpdate-RepositorySkills {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Plugin
    )

    $name = [string]$Plugin.name
    $enabled = Get-EntryEnabled -Entry $Plugin -HostName 'copilot'
    $source = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'source' -Default '')
    $repoPath = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'repoPath' -Default '')
    $skillsPath = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'skillsPath' -Default '')

    if ([string]::IsNullOrWhiteSpace($repoPath)) {
        throw "Repository-skills plugin '$name' is missing repoPath."
    }

    $repoPath = Resolve-ConfiguredPath -Path $repoPath

    if ([string]::IsNullOrWhiteSpace($skillsPath)) {
        $skillsPath = 'skills'
    }

    $sourceSkillsDir = Join-Path $repoPath $skillsPath
    $targetSkillsDir = Join-Path (Join-Path $env:USERPROFILE '.copilot') 'skills'

    if (-not $enabled) {
        if (-not (Test-Path -LiteralPath $targetSkillsDir -PathType Container)) {
            return 'already absent'
        }

        if (-not (Test-Path -LiteralPath $sourceSkillsDir -PathType Container)) {
            return 'already absent'
        }

        $removedCount = 0
        $sourceSkillFiles = Get-ChildItem -LiteralPath $sourceSkillsDir -File -Filter '*.md'
        foreach ($sourceSkillFile in $sourceSkillFiles) {
            $targetSkillFile = Join-Path $targetSkillsDir $sourceSkillFile.Name
            if (Test-Path -LiteralPath $targetSkillFile -PathType Leaf) {
                Remove-Item -LiteralPath $targetSkillFile -Force
                $removedCount += 1
            }
        }

        if ($removedCount -eq 0) {
            return 'already absent'
        }

        return "removed skills ($removedCount)"
    }

    if (-not (Test-Path -LiteralPath $sourceSkillsDir -PathType Container)) {
        Ensure-RepositoryPluginSource -PluginName $name -Source $source -RepoPath $repoPath
    }

    if (-not (Test-Path -LiteralPath $sourceSkillsDir -PathType Container)) {
        throw "Repository-skills source directory not found: $sourceSkillsDir"
    }

    if (-not (Test-Path -LiteralPath $targetSkillsDir -PathType Container)) {
        New-Item -ItemType Directory -Path $targetSkillsDir -Force | Out-Null
    }

    $copiedCount = 0
    $sourceSkillFiles = Get-ChildItem -LiteralPath $sourceSkillsDir -File -Filter '*.md'
    foreach ($sourceSkillFile in $sourceSkillFiles) {
        $targetSkillFile = Join-Path $targetSkillsDir $sourceSkillFile.Name
        Copy-Item -LiteralPath $sourceSkillFile.FullName -Destination $targetSkillFile -Force
        $copiedCount += 1
    }

    if ($copiedCount -eq 0) {
        return 'no skills found'
    }

    return "synced skills ($copiedCount)"
}

function Get-ClaudeMarketplaces {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $output = & $Cli.Command @('plugin', 'marketplace', 'list', '--json') 2>$null

    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to list configured Claude marketplaces.'
    }

    $known = @{}
    $text = ($output | Out-String).Trim()
    if ([string]::IsNullOrWhiteSpace($text)) {
        return $known
    }

    $parsed = $null
    try {
        $parsed = $text | ConvertFrom-Json
    }
    catch {
        return $known
    }

    foreach ($entry in (Get-ConfigArray -Value $parsed)) {
        $name = [string](Get-ObjectPropertyValue -Object $entry -Name 'name' -Default '')
        if (-not [string]::IsNullOrWhiteSpace($name)) {
            # A GitHub shorthand source reports 'repo'; a git URL source reports 'url'.
            $registered = [string](Get-ObjectPropertyValue -Object $entry -Name 'repo' -Default '')
            if ([string]::IsNullOrWhiteSpace($registered)) {
                $registered = [string](Get-ObjectPropertyValue -Object $entry -Name 'url' -Default '')
            }

            $known[$name.ToLowerInvariant()] = $registered
        }
    }

    return $known
}

function Ensure-ClaudeMarketplace {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [hashtable]$KnownMarketplaces,

        [Parameter(Mandatory = $true)]
        [object]$Marketplace,

        [Parameter(Mandatory = $true)]
        [hashtable]$RetiredMarketplaces
    )

    $name = [string](Get-ObjectPropertyValue -Object $Marketplace -Name 'name' -Default '')
    $source = [string](Get-ObjectPropertyValue -Object $Marketplace -Name 'source' -Default '')

    if ([string]::IsNullOrWhiteSpace($name)) {
        throw 'Claude marketplace entry is missing name.'
    }

    Write-Host ''
    Write-Host "=== Claude marketplace: $name ==="

    $key = $name.ToLowerInvariant()
    $repointed = $false
    $retired = @()

    foreach ($previous in (Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $Marketplace -Name 'previousNames' -Default $null))) {
        $previousKey = ([string]$previous).Trim().ToLowerInvariant()
        if ([string]::IsNullOrWhiteSpace($previousKey) -or $previousKey -eq $key -or -not $KnownMarketplaces.ContainsKey($previousKey)) {
            continue
        }

        Write-Host "  Retiring previous name '$previousKey'."
        if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'marketplace', 'remove', $previousKey))) {
            return 'failed'
        }

        $KnownMarketplaces.Remove($previousKey) | Out-Null
        $RetiredMarketplaces[$previousKey] = $true
        $retired += $previousKey
    }

    $renamedSuffix = ''
    if (@($retired).Count -gt 0) {
        $renamedSuffix = " (renamed from $($retired -join ', '))"
    }

    if ($KnownMarketplaces.ContainsKey($key)) {
        $registeredRepo = [string]$KnownMarketplaces[$key]
        $sourceMoved = -not [string]::IsNullOrWhiteSpace($registeredRepo) -and
            -not [string]::IsNullOrWhiteSpace($source) -and
            -not [string]::Equals($registeredRepo.Trim(), $source.Trim(), [System.StringComparison]::OrdinalIgnoreCase)

        if (-not $sourceMoved) {
            if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'marketplace', 'update', $name)) {
                return "updated$renamedSuffix"
            }

            return 'failed'
        }

        Write-Host "  Registered from '$registeredRepo', configured as '$source'; re-adding."
        if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'marketplace', 'remove', $name))) {
            return 'failed'
        }

        $KnownMarketplaces.Remove($key) | Out-Null
        $repointed = $true
    }

    if ([string]::IsNullOrWhiteSpace($source)) {
        throw "Claude marketplace '$name' is missing source."
    }

    if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'marketplace', 'add', $source)) {
        $KnownMarketplaces[$key] = $source
        if ($repointed) {
            return "repointed$renamedSuffix"
        }

        return "added$renamedSuffix"
    }

    return 'failed'
}

function Get-ClaudePluginListEntries {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $output = & $Cli.Command @('plugin', 'list', '--json') 2>$null

    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to list installed Claude plugins.'
    }

    $text = ($output | Out-String).Trim()
    if ([string]::IsNullOrWhiteSpace($text)) {
        return @()
    }

    try {
        return (Get-ConfigArray -Value ($text | ConvertFrom-Json))
    }
    catch {
        return @()
    }
}

function Get-InstalledClaudePlugins {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $installed = @{}

    # The list covers every scope; this script only manages user-scope installs, and a
    # project-scope entry for the same plugin may point at a different cached version.
    foreach ($entry in (Get-ClaudePluginListEntries -Cli $Cli)) {
        $id = [string](Get-ObjectPropertyValue -Object $entry -Name 'id' -Default '')
        $scope = [string](Get-ObjectPropertyValue -Object $entry -Name 'scope' -Default 'user')
        if ([string]::IsNullOrWhiteSpace($id) -or $scope -notmatch '(?i)^user$') {
            continue
        }

        $installed[$id.ToLowerInvariant()] = $entry
    }

    return $installed
}

function Uninstall-ClaudeRepositoryPlugin {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [string]$PluginId,

        [Parameter(Mandatory = $true)]
        [string]$Scope,

        [Parameter(Mandatory = $true)]
        [string]$ProjectPath
    )

    # A project- or local-scope uninstall acts on the project in the working directory. A
    # removed worktree leaves its record behind, so a missing directory is created for the
    # uninstall and deleted again afterwards.
    $createdRoot = $null
    if (-not (Test-Path -LiteralPath $ProjectPath -PathType Container)) {
        $createdRoot = $ProjectPath
        $parent = Split-Path -Path $createdRoot -Parent
        while (-not [string]::IsNullOrWhiteSpace($parent) -and -not (Test-Path -LiteralPath $parent -PathType Container)) {
            $createdRoot = $parent
            $parent = Split-Path -Path $createdRoot -Parent
        }

        New-Item -ItemType Directory -Path $ProjectPath -Force | Out-Null
    }

    Push-Location -LiteralPath $ProjectPath
    try {
        $PSNativeCommandUseErrorActionPreference = $false
        & $Cli.Command @('plugin', 'uninstall', $PluginId, '--scope', $Scope) 2>&1 | Out-Host
        return ($LASTEXITCODE -eq 0)
    }
    finally {
        Pop-Location
        if ($null -ne $createdRoot) {
            Remove-Item -LiteralPath $createdRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

function Remove-ClaudeRepositoryPluginDuplicates {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli
    )

    $entries = @(Get-ClaudePluginListEntries -Cli $Cli)

    $userIds = @{}
    foreach ($entry in $entries) {
        if ([string](Get-ObjectPropertyValue -Object $entry -Name 'scope' -Default '') -match '(?i)^user$') {
            $userIds[([string]$entry.id).ToLowerInvariant()] = $true
        }
    }

    # Group the repository-level installs per plugin so the summary gets one row per plugin.
    $duplicates = [ordered]@{}
    foreach ($entry in $entries) {
        $id = [string](Get-ObjectPropertyValue -Object $entry -Name 'id' -Default '')
        $scope = [string](Get-ObjectPropertyValue -Object $entry -Name 'scope' -Default '')
        $projectPath = [string](Get-ObjectPropertyValue -Object $entry -Name 'projectPath' -Default '')
        if ($scope -notmatch '(?i)^(project|local)$' -or [string]::IsNullOrWhiteSpace($projectPath) -or -not $userIds.ContainsKey($id.ToLowerInvariant())) {
            continue
        }

        if (-not $duplicates.Contains($id)) {
            $duplicates[$id] = @()
        }

        $duplicates[$id] += [PSCustomObject]@{ Scope = $scope.ToLowerInvariant(); ProjectPath = $projectPath }
    }

    $outcomes = @()
    foreach ($id in $duplicates.Keys) {
        Write-Host ''
        Write-Host "=== Claude plugin: $id (repository level) ==="

        $installs = @($duplicates[$id])
        $failed = 0
        foreach ($install in $installs) {
            Write-Host "  Uninstalling $($install.Scope)-scope install: $($install.ProjectPath)"
            try {
                if (-not (Uninstall-ClaudeRepositoryPlugin -Cli $Cli -PluginId $id -Scope $install.Scope -ProjectPath $install.ProjectPath)) {
                    $failed += 1
                }
            }
            catch {
                Write-Warning "Could not uninstall '$id' from '$($install.ProjectPath)': $($_.Exception.Message)"
                $failed += 1
            }
        }

        $status = "uninstalled at repository level ($(@($installs).Count))"
        if ($failed -gt 0) {
            $status = 'failed'
            Write-Warning "$failed of $(@($installs).Count) repository-level installs of '$id' were not uninstalled."
        }

        $outcomes += [PSCustomObject]@{ Id = $id; Status = $status }
    }

    return $outcomes
}

function Invoke-WithClaudeConfigDir {
    param(
        # Empty runs the action under the folder this script was started with.
        [AllowEmptyString()]
        [string]$Path = '',

        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    if ([string]::IsNullOrWhiteSpace($Path)) {
        & $Action
        return
    }

    $previous = $env:CLAUDE_CONFIG_DIR
    $env:CLAUDE_CONFIG_DIR = $Path
    try {
        & $Action
    }
    finally {
        $env:CLAUDE_CONFIG_DIR = $previous
    }
}

function Get-ClaudePluginCacheRoot {
    $configDir = [string]$env:CLAUDE_CONFIG_DIR
    if ([string]::IsNullOrWhiteSpace($configDir)) {
        $configDir = Join-Path $HOME '.claude'
    }

    return Join-Path $configDir 'plugins\cache'
}

function Remove-ClaudePluginCache {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path
    )

    if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path -LiteralPath $Path -PathType Container)) {
        return $true
    }

    $parent = Split-Path -Path $Path -Parent
    $leaf = Split-Path -Path $Path -Leaf

    # Leftovers of earlier runs whose delete hit a lock; best effort.
    foreach ($stale in @(Get-ChildItem -LiteralPath $parent -Directory -Filter "$leaf.stale-*" -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $stale.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }

    # Windows refuses to rename a folder while anything inside it is in use, so renaming first
    # either moves the whole copy aside or leaves it intact; a delete in place stops halfway.
    Write-Host "  Removing cached copy: $Path"
    $staleName = "$leaf.stale-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    try {
        Rename-Item -LiteralPath $Path -NewName $staleName -ErrorAction Stop
    }
    catch {
        Write-Warning "Kept cached copy '$Path' (in use by another process): $($_.Exception.Message)"
        return $false
    }

    Remove-Item -LiteralPath (Join-Path $parent $staleName) -Recurse -Force -ErrorAction SilentlyContinue
    return $true
}

function Get-ClaudePluginId {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Plugin,

        [Parameter(Mandatory = $true)]
        [string]$DefaultMarketplace
    )

    $name = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'claudeName' -Default '')
    if ([string]::IsNullOrWhiteSpace($name)) {
        $name = [string]$Plugin.name
    }

    $marketplace = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'claudeMarketplace' -Default '')
    if ([string]::IsNullOrWhiteSpace($marketplace)) {
        $marketplace = $DefaultMarketplace
    }

    if ([string]::IsNullOrWhiteSpace($marketplace)) {
        throw "Plugin '$name' has no Claude marketplace; add one under 'claude.marketplaces' in the config."
    }

    return "$name@$marketplace"
}

function InstallOrUpdate-ClaudePlugin {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [hashtable]$InstalledPlugins,

        [Parameter(Mandatory = $true)]
        [object]$Plugin,

        [Parameter(Mandatory = $true)]
        [string]$DefaultMarketplace,

        # 'claude' or 'herdr': whose 'enabled' label decides.
        [Parameter(Mandatory = $true)]
        [string]$HostName
    )

    $kind = [string](Get-ObjectPropertyValue -Object $Plugin -Name 'kind' -Default '')
    $enabled = Get-EntryEnabled -Entry $Plugin -HostName $HostName
    $pluginId = Get-ClaudePluginId -Plugin $Plugin -DefaultMarketplace $DefaultMarketplace
    $key = $pluginId.ToLowerInvariant()

    Write-Host ''
    Write-Host "=== Claude plugin: $pluginId ==="

    if ($kind -eq 'repository-skills' -or $kind -eq 'repository-canvases') {
        return "skipped (kind '$kind' is Copilot-only)"
    }

    if (-not $enabled) {
        if (-not $InstalledPlugins.ContainsKey($key)) {
            return 'already absent'
        }

        if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'uninstall', $pluginId, '--scope', 'user')) {
            $InstalledPlugins.Remove($key) | Out-Null
            return 'uninstalled'
        }

        return 'failed'
    }

    if ($InstalledPlugins.ContainsKey($key)) {
        # 'plugin update' keeps a cached copy whose version number did not change; drop it so
        # the update re-materializes the plugin from the marketplace.
        $installPath = [string](Get-ObjectPropertyValue -Object $InstalledPlugins[$key] -Name 'installPath' -Default '')
        $cacheCleared = Remove-ClaudePluginCache -Path $installPath

        if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'update', $pluginId))) {
            return 'failed'
        }

        $status = 'updated'
        if (-not $cacheCleared) {
            $status = 'updated (stale cache kept)'
        }

        $isEnabled = [bool](Get-ObjectPropertyValue -Object $InstalledPlugins[$key] -Name 'enabled' -Default $true)
        if (-not $isEnabled) {
            if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'enable', $pluginId))) {
                return 'failed'
            }

            return "$status and enabled"
        }

        return $status
    }

    if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('plugin', 'install', $pluginId, '--scope', 'user')) {
        $InstalledPlugins[$key] = $null
        return 'installed'
    }

    return 'failed'
}

function Get-ClaudeSettingsPath {
    $configDir = [string]$env:CLAUDE_CONFIG_DIR
    if ([string]::IsNullOrWhiteSpace($configDir)) {
        $configDir = Join-Path $HOME '.claude'
    }

    return Join-Path $configDir 'settings.json'
}

function Merge-ClaudePermissions {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,

        [string[]]$Allow = @(),

        [string[]]$Deny = @()
    )

    # System.Text.Json keeps every other key, its order and its value as written; ConvertTo-Json
    # would turn date-like strings into dates and re-escape characters.
    if ($null -eq ('System.Text.Json.Nodes.JsonNode' -as [type])) {
        return 'skipped (needs PowerShell 7)'
    }

    $text = ''
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        $text = [System.IO.File]::ReadAllText($Path)
    }

    if ([string]::IsNullOrWhiteSpace($text)) {
        $root = [System.Text.Json.Nodes.JsonObject]::new()
    }
    else {
        $root = [System.Text.Json.Nodes.JsonNode]::Parse($text)
        if ($root -isnot [System.Text.Json.Nodes.JsonObject]) {
            throw "Claude settings '$Path' is not a JSON object."
        }
    }

    $permissions = $null
    if (-not $root.TryGetPropertyValue('permissions', [ref]$permissions) -or $null -eq $permissions) {
        $permissions = [System.Text.Json.Nodes.JsonObject]::new()
        $root['permissions'] = $permissions
    }
    elseif ($permissions -isnot [System.Text.Json.Nodes.JsonObject]) {
        throw "'permissions' in Claude settings '$Path' is not a JSON object."
    }

    $added = @()
    foreach ($listName in @('allow', 'deny')) {
        $rules = if ($listName -eq 'allow') { $Allow } else { $Deny }
        $rules = @($rules | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
        if ($rules.Count -eq 0) {
            continue
        }

        $list = $null
        if (-not $permissions.TryGetPropertyValue($listName, [ref]$list) -or $null -eq $list) {
            $list = [System.Text.Json.Nodes.JsonArray]::new()
            $permissions[$listName] = $list
        }
        elseif ($list -isnot [System.Text.Json.Nodes.JsonArray]) {
            throw "'permissions.$listName' in Claude settings '$Path' is not a JSON array."
        }

        $present = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
        foreach ($item in $list) {
            if ($null -ne $item -and $item.GetValueKind() -eq [System.Text.Json.JsonValueKind]::String) {
                $present.Add($item.ToString()) | Out-Null
            }
        }

        $count = 0
        foreach ($rule in $rules) {
            if ($present.Add($rule)) {
                $list.Add([System.Text.Json.Nodes.JsonValue]::Create([string]$rule))
                $count++
            }
        }

        if ($count -gt 0) {
            $added += "$count $listName"
        }
    }

    if (@($added).Count -eq 0) {
        return 'already present'
    }

    $options = [System.Text.Json.JsonSerializerOptions]::new()
    $options.WriteIndented = $true
    $options.Encoder = [System.Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
    $json = $root.ToJsonString($options) -replace "`r`n", "`n"
    if ($text.Contains("`r`n")) {
        $json = $json -replace "`n", "`r`n"
    }

    if ($text.EndsWith("`n") -or [string]::IsNullOrWhiteSpace($text)) {
        $json += $(if ($text.Contains("`r`n")) { "`r`n" } else { "`n" })
    }

    $directory = Split-Path -Parent $Path
    if (-not [string]::IsNullOrWhiteSpace($directory) -and -not (Test-Path -LiteralPath $directory -PathType Container)) {
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
    }

    # Write beside the file and move it over, so a failed write never leaves half a settings file.
    $temporaryPath = "$Path.tmp"
    [System.IO.File]::WriteAllText($temporaryPath, $json, [System.Text.UTF8Encoding]::new($false))
    [System.IO.File]::Move($temporaryPath, $Path, $true)

    return "added $($added -join ', ')"
}

function Get-ClaudeMcpServerDetails {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [string]$Name
    )

    # Claude returns "not found" for absent names; handle both stderr and thrown native errors.
    $PSNativeCommandUseErrorActionPreference = $false
    try {
        $output = & $Cli.Command @('mcp', 'get', $Name) 2>&1
    }
    catch {
        $errorText = ($_ | Out-String)
        if ($errorText -match '(?i)No\s+MCP\s+server\s+named') {
            return $null
        }

        throw
    }

    if ($LASTEXITCODE -ne 0) {
        $text = ($output | Out-String)
        # Claude returns an error and a list of configured servers when the name is absent.
        if ($text -match '(?i)No\s+MCP\s+server\s+named') {
            return $null
        }

        throw "Failed to query Claude MCP server '$Name': $text"
    }

    $text = ($output | Out-String)
    $details = @{
        Scope   = ''
        Command = ''
    }

    if ($text -match '(?m)^\s*Scope:\s*(.+)$') {
        $details.Scope = $matches[1].Trim()
    }

    if ($text -match '(?m)^\s*Command:\s*(.+)$') {
        $details.Command = $matches[1].Trim()
    }

    return $details
}

function Get-ClaudeUserMcpServerConfig {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name
    )

    $configDir = $env:CLAUDE_CONFIG_DIR
    if ([string]::IsNullOrWhiteSpace($configDir)) {
        $path = Join-Path $HOME '.claude.json'
    }
    else {
        $path = Join-Path $configDir '.claude.json'
    }

    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        return $null
    }

    $text = Get-Content -LiteralPath $path -Raw

    # .claude.json keys its 'projects' by folder path, and Claude may record one folder twice with a
    # different drive-letter case, which ConvertFrom-Json refuses. Parse only 'mcpServers' when
    # System.Text.Json is available (PowerShell 7), which accepts keys differing only in case.
    if ($null -ne ('System.Text.Json.Nodes.JsonNode' -as [type])) {
        $root = [System.Text.Json.Nodes.JsonNode]::Parse($text)
        $serversNode = $null
        if ($root -isnot [System.Text.Json.Nodes.JsonObject] -or -not $root.TryGetPropertyValue('mcpServers', [ref]$serversNode) -or $null -eq $serversNode) {
            return $null
        }

        $servers = $serversNode.ToJsonString() | ConvertFrom-Json
    }
    else {
        $servers = Get-ObjectPropertyValue -Object ($text | ConvertFrom-Json) -Name 'mcpServers' -Default $null
    }

    return (Get-ObjectPropertyValue -Object $servers -Name $Name -Default $null)
}

function Register-ClaudeHttpMcpServer {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [string]$Name,

        [Parameter(Mandatory = $true)]
        [object]$Claude,

        [AllowNull()]
        [hashtable]$Details
    )

    $url = [string](Get-ObjectPropertyValue -Object $Claude -Name 'url' -Default '')
    $headersHelper = [string](Get-ObjectPropertyValue -Object $Claude -Name 'headersHelper' -Default '')
    if (-not [string]::IsNullOrWhiteSpace($headersHelper)) {
        $headersHelper = [Environment]::ExpandEnvironmentVariables($headersHelper)
    }

    $desired = [ordered]@{ type = 'http'; url = $url }
    if (-not [string]::IsNullOrWhiteSpace($headersHelper)) {
        $desired.headersHelper = $headersHelper
    }

    $json = $desired | ConvertTo-Json -Compress

    if ($null -ne $Details) {
        if ($Details.Scope -notmatch '(?i)user') {
            return "left alone (scope: $($Details.Scope))"
        }

        $current = Get-ClaudeUserMcpServerConfig -Name $Name
        $currentUrl = [string](Get-ObjectPropertyValue -Object $current -Name 'url' -Default '')
        $currentHelper = [string](Get-ObjectPropertyValue -Object $current -Name 'headersHelper' -Default '')
        if ($currentUrl -eq $url -and $currentHelper -eq $headersHelper) {
            return 'already registered'
        }

        Write-Host "  Configuration changed; re-registering."
        if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('mcp', 'remove', $Name, '--scope', 'user'))) {
            return 'failed'
        }

        $registered = 're-registered'
    }
    else {
        $registered = 'registered'
    }

    # Pass the JSON with standard escaping, even when the CLI is an npm .cmd shim.
    $PSNativeCommandArgumentPassing = 'Standard'
    if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('mcp', 'add-json', '--scope', 'user', $Name, $json)) {
        return $registered
    }

    return 'failed'
}

function Register-ClaudeMcpServer {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Cli,

        [Parameter(Mandatory = $true)]
        [object]$Server,

        # 'claude' or 'herdr': whose 'enabled' label decides.
        [Parameter(Mandatory = $true)]
        [string]$HostName
    )

    $enabled = Get-EntryEnabled -Entry $Server -HostName $HostName
    $claude = Get-ObjectPropertyValue -Object $Server -Name 'claude' -Default $null

    if ($null -eq $claude) {
        return 'skipped (no claude section)'
    }

    $name = [string](Get-ObjectPropertyValue -Object $claude -Name 'name' -Default '')
    if ([string]::IsNullOrWhiteSpace($name)) {
        $name = [string](Get-ObjectPropertyValue -Object $Server -Name 'name' -Default '')
    }

    $command = [string](Get-ObjectPropertyValue -Object $claude -Name 'command' -Default '')
    $serverArgs = @()
    foreach ($value in (Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $claude -Name 'args'))) {
        $serverArgs += [string]$value
    }

    if ([string]::IsNullOrWhiteSpace($name)) {
        throw "MCP server '$(Get-ObjectPropertyValue -Object $Server -Name 'packageId' -Default '')' is missing a Claude server name."
    }

    Write-Host ''
    Write-Host "=== Claude MCP server: $name ==="

    $details = Get-ClaudeMcpServerDetails -Cli $Cli -Name $name

    if (-not $enabled) {
        if ($null -eq $details) {
            return 'already absent'
        }

        if ($details.Scope -notmatch '(?i)user') {
            return "left alone (scope: $($details.Scope))"
        }

        if (Invoke-ClaudeCommand -Cli $Cli -Arguments @('mcp', 'remove', $name, '--scope', 'user')) {
            return 'unregistered'
        }

        return 'failed'
    }

    $url = [string](Get-ObjectPropertyValue -Object $claude -Name 'url' -Default '')
    if (-not [string]::IsNullOrWhiteSpace($url)) {
        return (Register-ClaudeHttpMcpServer -Cli $Cli -Name $name -Claude $claude -Details $details)
    }

    if ([string]::IsNullOrWhiteSpace($command)) {
        throw "MCP server '$name' is enabled for Claude but has neither claude.command nor claude.url."
    }

    if ($null -ne $details) {
        if ($details.Scope -notmatch '(?i)user') {
            return "left alone (scope: $($details.Scope))"
        }

        if ($details.Command -eq $command) {
            return 'already registered'
        }

        Write-Host "  Command changed ('$($details.Command)' -> '$command'); re-registering."
        if (-not (Invoke-ClaudeCommand -Cli $Cli -Arguments @('mcp', 'remove', $name, '--scope', 'user'))) {
            return 'failed'
        }

        if (Invoke-ClaudeCommand -Cli $Cli -Arguments (@('mcp', 'add', '--scope', 'user', $name, '--', $command) + $serverArgs)) {
            return 're-registered'
        }

        return 'failed'
    }

    if (Invoke-ClaudeCommand -Cli $Cli -Arguments (@('mcp', 'add', '--scope', 'user', $name, '--', $command) + $serverArgs)) {
        return 'registered'
    }

    return 'failed'
}

function Get-ProtectedProcessIds {
    $ids = @{}
    $currentId = $PID

    while ($currentId -gt 0 -and -not $ids.ContainsKey($currentId)) {
        $ids[$currentId] = $true

        $info = Get-CimInstance -ClassName Win32_Process -Filter "ProcessId = $currentId" -ErrorAction SilentlyContinue
        if ($null -eq $info) {
            break
        }

        $currentId = [int]$info.ParentProcessId
    }

    return $ids
}

function Stop-ConflictingProcess {
    param(
        [string[]]$Names = @(),

        [string[]]$PathPrefixes = @()
    )

    $protectedIds = Get-ProtectedProcessIds
    $stopped = @()

    foreach ($process in @(Get-Process -ErrorAction SilentlyContinue)) {
        if ($protectedIds.ContainsKey($process.Id)) {
            continue
        }

        $matched = $false
        foreach ($name in $Names) {
            if ($process.Name -eq $name) {
                $matched = $true
                break
            }
        }

        if (-not $matched -and @($PathPrefixes).Count -gt 0) {
            $path = ''
            try {
                $path = [string]$process.Path
            }
            catch {
                $path = ''
            }

            if (-not [string]::IsNullOrWhiteSpace($path)) {
                foreach ($prefix in $PathPrefixes) {
                    if ($path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                        $matched = $true
                        break
                    }
                }
            }
        }

        if (-not $matched) {
            continue
        }

        Write-Host "  Stopping $($process.Name) (PID: $($process.Id))"
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $stopped += $process
    }

    if (@($stopped).Count -gt 0) {
        foreach ($process in $stopped) {
            try {
                $process.WaitForExit(5000) | Out-Null
            }
            catch {
                # Process already gone.
            }
        }

        # Windows releases file handles slightly after process exit.
        Start-Sleep -Milliseconds 500
    }

    return @($stopped).Count
}

function Get-McpServerProcessNames {
    param(
        [object[]]$Servers = @()
    )

    $names = @()
    foreach ($server in $Servers) {
        $claude = Get-ObjectPropertyValue -Object $server -Name 'claude' -Default $null
        $command = [string](Get-ObjectPropertyValue -Object $claude -Name 'command' -Default '')
        if (-not [string]::IsNullOrWhiteSpace($command)) {
            $names += [System.IO.Path]::GetFileNameWithoutExtension($command)
        }
    }

    return $names
}

function Stop-ToolProcesses {
    param(
        [object[]]$Servers = @(),

        [string[]]$HostProcessNames = @()
    )

    Write-Host ''
    Write-Host '=== Closing processes that lock tool files ==='

    $names = @(Get-McpServerProcessNames -Servers $Servers) + $HostProcessNames |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
        Sort-Object -Unique

    $pathPrefixes = @(Join-Path $env:USERPROFILE '.dotnet\tools')

    $count = Stop-ConflictingProcess -Names $names -PathPrefixes $pathPrefixes
    if ($count -eq 0) {
        Write-Host '  No conflicting processes found.'
    }
    else {
        Write-Host "  Stopped $count process(es)."
    }
}

function Clean-LockedMcpServer {
    param(
        [Parameter(Mandatory = $true)]
        [string]$PackageId
    )

    $toolStoreBase = Join-Path $env:USERPROFILE '.dotnet\tools\.store'
    $toolDirectory = Get-ChildItem -Path $toolStoreBase -Directory -Filter "*$PackageId*" -ErrorAction SilentlyContinue | Select-Object -First 1

    if ($toolDirectory) {
        Write-Host "  Attempting to release locked tool directory: $($toolDirectory.FullName)"
        Stop-ConflictingProcess -PathPrefixes @($toolDirectory.FullName) | Out-Null
    }

    # Attempt to uninstall
    $uninstallAttempts = 0
    $maxAttempts = 3

    while ($uninstallAttempts -lt $maxAttempts) {
        $uninstallAttempts++
        Write-Host "  Uninstall attempt $uninstallAttempts of $maxAttempts..."

        if (Invoke-DotNetCommand -Arguments @('tool', 'uninstall', '--global', $PackageId)) {
            Write-Host "  Successfully uninstalled locked tool."
            return $true
        }

        if ($uninstallAttempts -lt $maxAttempts) {
            Start-Sleep -Milliseconds 1000
        }
    }

    return $false
}

function InstallOrUpdate-McpServer {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$InstalledTools,

        [Parameter(Mandatory = $true)]
        [object]$Server
    )

    $name = [string]$Server.name
    $packageId = [string]$Server.packageId
    $enabled = [bool]$Server.enabled
    $key = $packageId.ToLowerInvariant()

    if ([string]::IsNullOrWhiteSpace($packageId)) {
        throw 'MCP server entry is missing packageId.'
    }

    Write-Host ''
    if ([string]::IsNullOrWhiteSpace($name)) {
        Write-Host "=== MCP server: $packageId ==="
    }
    else {
        Write-Host "=== MCP server: $name ($packageId) ==="
    }

    if (-not $enabled) {
        if (-not $InstalledTools.ContainsKey($key)) {
            return 'already absent'
        }

        if (Invoke-DotNetCommand -Arguments @('tool', 'uninstall', '--global', $packageId)) {
            $InstalledTools.Remove($key) | Out-Null
            return 'uninstalled'
        }

        # If uninstall failed, try cleanup and retry
        if (Clean-LockedMcpServer -PackageId $packageId) {
            $InstalledTools.Remove($key) | Out-Null
            return 'uninstalled (after cleanup)'
        }

        return 'failed'
    }

    if ($InstalledTools.ContainsKey($key)) {
        if (Invoke-DotNetCommand -Arguments @('tool', 'update', '--global', $packageId)) {
            return 'updated (NuGet)'
        }

        # If update failed, try uninstall + reinstall
        Write-Host "  Update failed. Attempting uninstall + reinstall..."
        if (Clean-LockedMcpServer -PackageId $packageId) {
            $InstalledTools.Remove($key) | Out-Null
            Start-Sleep -Milliseconds 500

            if (Invoke-DotNetCommand -Arguments @('tool', 'install', '--global', $packageId)) {
                $InstalledTools[$key] = $true
                return 'reinstalled (after cleanup)'
            }
        }

        return 'failed'
    }

    if (Invoke-DotNetCommand -Arguments @('tool', 'install', '--global', $packageId)) {
        $InstalledTools[$key] = $true
        return 'installed (NuGet)'
    }

    return 'failed'
}

function Get-NpmCli {
    # Prefer the .cmd shim: npm.ps1 can be blocked by the execution policy.
    foreach ($candidate in @('npm.cmd', 'npm')) {
        $command = Get-Command $candidate -ErrorAction SilentlyContinue
        if ($command) {
            return [string]$command.Source
        }
    }

    return $null
}

function Get-NpmGlobalPackageVersions {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Npm
    )

    $output = & $Npm @('ls', '--global', '--depth=0', '--json') 2>$null

    $versions = @{}
    $text = ($output | Out-String).Trim()
    if ([string]::IsNullOrWhiteSpace($text)) {
        return $versions
    }

    $dependencies = Get-ObjectPropertyValue -Object ($text | ConvertFrom-Json) -Name 'dependencies' -Default $null
    if ($null -eq $dependencies) {
        return $versions
    }

    foreach ($property in $dependencies.PSObject.Properties) {
        $versions[$property.Name.ToLowerInvariant()] = [string](Get-ObjectPropertyValue -Object $property.Value -Name 'version' -Default '')
    }

    return $versions
}

function InstallOrUpdate-NpmTool {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Npm,

        [Parameter(Mandatory = $true)]
        [hashtable]$InstalledPackages,

        [Parameter(Mandatory = $true)]
        [object]$Tool
    )

    $name = [string](Get-ObjectPropertyValue -Object $Tool -Name 'name' -Default '')
    $package = [string](Get-ObjectPropertyValue -Object $Tool -Name 'npmPackage' -Default '')
    $enabled = [bool](Get-ObjectPropertyValue -Object $Tool -Name 'enabled' -Default $false)
    $key = $package.ToLowerInvariant()

    if ([string]::IsNullOrWhiteSpace($package)) {
        throw "CLI tool '$name' is missing npmPackage."
    }

    Write-Host ''
    Write-Host "=== CLI tool: $name ($package) ==="

    if (-not $enabled) {
        if (-not $InstalledPackages.ContainsKey($key)) {
            return 'already absent'
        }

        & $Npm @('uninstall', '--global', $package) 2>&1 | Out-Host
        if ($LASTEXITCODE -eq 0) {
            $InstalledPackages.Remove($key) | Out-Null
            return 'uninstalled'
        }

        return 'failed'
    }

    & $Npm @('install', '--global', "$package@latest") 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) {
        return 'failed'
    }

    if (-not $InstalledPackages.ContainsKey($key)) {
        return 'installed (npm)'
    }

    return 'updated (npm)'
}

function InstallOrUpdate-DotNetCliTool {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$InstalledTools,

        [Parameter(Mandatory = $true)]
        [object]$Tool
    )

    $name = [string](Get-ObjectPropertyValue -Object $Tool -Name 'name' -Default '')
    $packageId = [string](Get-ObjectPropertyValue -Object $Tool -Name 'dotnetTool' -Default '')
    $enabled = [bool](Get-ObjectPropertyValue -Object $Tool -Name 'enabled' -Default $false)
    $key = $packageId.ToLowerInvariant()

    if ([string]::IsNullOrWhiteSpace($packageId)) {
        throw "CLI tool '$name' is missing dotnetTool."
    }

    Write-Host ''
    Write-Host "=== CLI tool: $name ($packageId) ==="

    if (-not $enabled) {
        if (-not $InstalledTools.ContainsKey($key)) {
            return 'already absent'
        }

        if (Invoke-DotNetCommand -Arguments @('tool', 'uninstall', '--global', $packageId)) {
            $InstalledTools.Remove($key) | Out-Null
            return 'uninstalled'
        }

        return 'failed'
    }

    if ($InstalledTools.ContainsKey($key)) {
        if (Invoke-DotNetCommand -Arguments @('tool', 'update', '--global', $packageId)) {
            return 'updated (NuGet)'
        }

        return 'failed'
    }

    if (Invoke-DotNetCommand -Arguments @('tool', 'install', '--global', $packageId)) {
        $InstalledTools[$key] = $true
        return 'installed (NuGet)'
    }

    return 'failed'
}

function Get-SelfUpdatingToolVersion {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Command
    )

    if (-not (Test-Path -LiteralPath $Command -PathType Leaf)) {
        return ''
    }

    $output = & $Command @('--version') 2>$null | Select-Object -First 1
    return ([string]$output).Trim() -replace '\+.*$', ''
}

function InstallOrUpdate-SelfUpdatingTool {
    param(
        [Parameter(Mandatory = $true)]
        [object]$Tool
    )

    $name = [string](Get-ObjectPropertyValue -Object $Tool -Name 'name' -Default '')
    $command = [string](Get-ObjectPropertyValue -Object $Tool -Name 'command' -Default '')
    $installScript = [string](Get-ObjectPropertyValue -Object $Tool -Name 'installScript' -Default '')
    $enabled = [bool](Get-ObjectPropertyValue -Object $Tool -Name 'enabled' -Default $false)
    $updateArgs = @()
    foreach ($value in (Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $Tool -Name 'updateArgs'))) {
        $updateArgs += [string]$value
    }

    if ([string]::IsNullOrWhiteSpace($command)) {
        throw "CLI tool '$name' is missing command."
    }

    $command = Resolve-ConfiguredPath -Path $command

    Write-Host ''
    Write-Host "=== CLI tool: $name ($command) ==="

    if (-not $enabled) {
        return 'left alone (disabled; remove it by hand)'
    }

    if (Test-Path -LiteralPath $command -PathType Leaf) {
        & $command @updateArgs 2>&1 | Out-Host
        if ($LASTEXITCODE -eq 0) {
            return 'updated (self)'
        }

        return 'failed'
    }

    if ([string]::IsNullOrWhiteSpace($installScript)) {
        return 'missing (no installScript)'
    }

    Write-Host "  Not installed; running $installScript"
    & ([scriptblock]::Create((Invoke-RestMethod -Uri $installScript))) | Out-Host
    if (Test-Path -LiteralPath $command -PathType Leaf) {
        return 'installed (script)'
    }

    return 'failed'
}

if (-not (Test-Path -LiteralPath $ConfigPath -PathType Leaf)) {
    throw "Config file not found: $ConfigPath"
}

$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
$plugins = Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $config -Name 'plugins')
$mcpServers = Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $config -Name 'mcpServers')
$cliTools = Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $config -Name 'cliTools')
$claudeConfig = Get-ObjectPropertyValue -Object $config -Name 'claude' -Default $null
$claudeMarketplaces = Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $claudeConfig -Name 'marketplaces')
# herdr's folders are this PC's: they come from the parameters, never from the list.
$herdrConfigDir = Resolve-HerdrFolder -Path $HerdrConfigDir
$herdrAccountDirs = @(Get-ConfigArray -Value $HerdrAccounts |
    ForEach-Object { Resolve-HerdrFolder -Path ([string]$_) } |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) })

$duplicateMcpPackageIds = Test-HasDuplicateMcpServerPackageIds -Servers $mcpServers
if (@($duplicateMcpPackageIds).Count -gt 0) {
    throw "Config contains duplicate MCP server packageId values: $($duplicateMcpPackageIds -join ', ')"
}

$targetCopilot = ($Target -eq 'Both') -or ($Target -eq 'Copilot')
$targetClaude = ($Target -eq 'Both') -or ($Target -eq 'Claude')
$targetHerdr = ($Target -eq 'Both') -or ($Target -eq 'Herdr')
if ($Target -eq 'Herdr' -and [string]::IsNullOrWhiteSpace($herdrConfigDir)) {
    throw "Target 'Herdr' needs -HerdrConfigDir to name an existing folder."
}

$copilotPlugins = @()
$claudePlugins = @()
$herdrPlugins = @()
foreach ($plugin in $plugins) {
    if ($targetCopilot -and (Test-EntryTargetsHost -Entry $plugin -HostName 'copilot')) {
        $copilotPlugins += $plugin
    }

    if ($targetClaude -and (Test-EntryTargetsHost -Entry $plugin -HostName 'claude')) {
        $claudePlugins += $plugin
    }

    if ($targetHerdr -and -not [string]::IsNullOrWhiteSpace($herdrConfigDir) -and (Test-EntryTargetsHost -Entry $plugin -HostName 'herdr')) {
        $herdrPlugins += $plugin
    }
}

$sharedServers = @()
$claudeServers = @()
$herdrServers = @()
foreach ($server in $mcpServers) {
    $forCopilot = $targetCopilot -and (Test-EntryTargetsHost -Entry $server -HostName 'copilot')
    $forClaude = $targetClaude -and (Test-EntryTargetsHost -Entry $server -HostName 'claude')
    $forHerdr = $targetHerdr -and $herdrAccountDirs.Count -gt 0 -and (Test-EntryTargetsHost -Entry $server -HostName 'herdr')

    # Only a server shipped as a .NET tool is installed; an HTTP server is only registered.
    $packageId = [string](Get-ObjectPropertyValue -Object $server -Name 'packageId' -Default '')
    if (($forCopilot -or $forClaude -or $forHerdr) -and -not [string]::IsNullOrWhiteSpace($packageId)) {
        $sharedServers += $server
    }

    if ($forClaude) {
        $claudeServers += $server
    }

    if ($forHerdr) {
        $herdrServers += $server
    }
}

if (@($sharedServers).Count -gt 0 -and -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The 'dotnet' CLI command was not found in PATH."
}

$copilotCli = $null
if (@($copilotPlugins).Count -gt 0) {
    $copilotCli = Get-CopilotCli
    if ($null -eq $copilotCli) {
        if ($Target -eq 'Copilot') {
            throw "The Copilot CLI was not found: install 'copilot' (npm install -g @github/copilot) or make 'gh copilot' work."
        }

        Write-Warning "The Copilot CLI was not found ('copilot' or 'gh copilot'); skipping Copilot plugins."
    }
}

$claudeCli = $null
if ((@($claudePlugins).Count + @($claudeServers).Count + @($herdrPlugins).Count + @($herdrServers).Count) -gt 0) {
    $claudeCli = Get-ClaudeCli
    if ($null -eq $claudeCli) {
        if ($Target -eq 'Claude' -or $Target -eq 'Herdr') {
            throw "The 'claude' CLI command was not found in PATH or in the Claude desktop app install directory."
        }

        Write-Warning "The 'claude' CLI command was not found; skipping Claude plugins and MCP registration."
    }
}

if (-not $SkipProcessShutdown) {
    $hostProcessNames = @()
    if ($targetCopilot) {
        $hostProcessNames += 'copilot'
    }

    if ($targetClaude -or @($herdrPlugins).Count -gt 0) {
        $hostProcessNames += 'claude'
    }

    Stop-ToolProcesses -Servers $sharedServers -HostProcessNames $hostProcessNames
}

$results = @()
$stopRequested = $false

function Add-Result {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Type,

        [Parameter(Mandatory = $true)]
        [string]$HostName,

        [Parameter(Mandatory = $true)]
        [string]$Name,

        [Parameter(Mandatory = $true)]
        [bool]$Enabled,

        [Parameter(Mandatory = $true)]
        [string]$Status,

        # Key into the installed-version list for this host, looked up after every install ran.
        [string]$VersionKey = '',

        # A version known up front (a repository source's commit); wins over VersionKey.
        [string]$Version = ''
    )

    $script:results += [PSCustomObject]@{
        Type       = $Type
        Host       = $HostName
        Name       = $Name
        Enabled    = $Enabled
        Version    = $Version
        Status     = $Status
        VersionKey = $VersionKey.ToLowerInvariant()
    }

    if ($Status -eq 'failed' -and -not $ContinueOnError) {
        $script:stopRequested = $true
    }
}

if ($null -ne $copilotCli) {
    $installedCopilotPlugins = Get-InstalledCopilotPlugins -Cli $copilotCli

    foreach ($plugin in $copilotPlugins) {
        try {
            $status = InstallOrUpdate-CopilotPlugin -Cli $copilotCli -InstalledPlugins $installedCopilotPlugins -Plugin $plugin
        }
        catch {
            $status = 'failed'
            Write-Error $_
        }

        $repositoryVersion = ''
        $pluginKind = [string](Get-ObjectPropertyValue -Object $plugin -Name 'kind' -Default '')
        if ($pluginKind -eq 'repository-skills' -or $pluginKind -eq 'repository-canvases') {
            $repositoryVersion = Get-RepositoryVersion -Plugin $plugin
        }

        Add-Result -Type 'plugin' -HostName 'copilot' -Name ([string]$plugin.name) -Enabled (Get-EntryEnabled -Entry $plugin -HostName 'copilot') -Status $status -VersionKey ([string]$plugin.name) -Version $repositoryVersion

        if ($stopRequested) {
            break
        }
    }
}

# Reconciles the marketplaces, plugins and permissions of the Claude config folder in effect.
function Update-ClaudeHostPlugins {
    param(
        [Parameter(Mandatory = $true)]
        [string]$HostName,

        [object[]]$Plugins = @()
    )

    if ($stopRequested -or $null -eq $claudeCli -or @($Plugins).Count -eq 0) {
        return
    }

    $knownMarketplaces = Get-ClaudeMarketplaces -Cli $claudeCli
    $retiredMarketplaces = @{}

    foreach ($marketplace in $claudeMarketplaces) {
        try {
            $status = Ensure-ClaudeMarketplace -Cli $claudeCli -KnownMarketplaces $knownMarketplaces -Marketplace $marketplace -RetiredMarketplaces $retiredMarketplaces
        }
        catch {
            $status = 'failed'
            Write-Error $_
        }

        Add-Result -Type 'marketplace' -HostName $HostName -Name ([string](Get-ObjectPropertyValue -Object $marketplace -Name 'name' -Default '')) -Enabled $true -Status $status

        if ($stopRequested) {
            break
        }
    }

    $defaultMarketplace = ''
    if (@($claudeMarketplaces).Count -gt 0) {
        $defaultMarketplace = [string](Get-ObjectPropertyValue -Object $claudeMarketplaces[0] -Name 'name' -Default '')
    }

    if (-not $stopRequested) {
        $installedClaudePlugins = Get-InstalledClaudePlugins -Cli $claudeCli

        foreach ($installedId in @($installedClaudePlugins.Keys)) {
            $installedMarketplace = ($installedId -split '@', 2)[-1]
            if (-not $retiredMarketplaces.ContainsKey($installedMarketplace)) {
                continue
            }

            Write-Host ''
            Write-Host "=== Claude plugin: $installedId ==="
            Write-Host "  Installed from retired marketplace '$installedMarketplace'."
            $status = 'failed'
            if (Invoke-ClaudeCommand -Cli $claudeCli -Arguments @('plugin', 'uninstall', $installedId, '--scope', 'user')) {
                $installedClaudePlugins.Remove($installedId) | Out-Null
                $status = 'uninstalled (marketplace renamed)'
            }

            Add-Result -Type 'plugin' -HostName $HostName -Name $installedId -Enabled $false -Status $status

            if ($stopRequested) {
                break
            }
        }

        if (-not $stopRequested) {
            # A previous marketplace name leaves its cache behind, whether it was retired in this
            # run or on an earlier one; only a name that is still registered keeps its cache.
            $cacheRoot = Get-ClaudePluginCacheRoot
            $previousNames = @()
            foreach ($marketplace in $claudeMarketplaces) {
                foreach ($previous in (Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $marketplace -Name 'previousNames' -Default $null))) {
                    $previousNames += ([string]$previous).Trim().ToLowerInvariant()
                }
            }

            foreach ($previousName in ($previousNames | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Sort-Object -Unique)) {
                if ($knownMarketplaces.ContainsKey($previousName)) {
                    continue
                }

                $previousCache = Join-Path $cacheRoot $previousName
                if (Test-Path -LiteralPath $previousCache -PathType Container) {
                    Write-Host ''
                    Write-Host "=== Claude plugin cache: $previousName ==="
                    Remove-ClaudePluginCache -Path $previousCache | Out-Null
                }
            }
        }

        foreach ($plugin in $Plugins) {
            try {
                $status = InstallOrUpdate-ClaudePlugin -Cli $claudeCli -InstalledPlugins $installedClaudePlugins -Plugin $plugin -DefaultMarketplace $defaultMarketplace -HostName $HostName
            }
            catch {
                $status = 'failed'
                Write-Error $_
            }

            $claudePluginId = ''
            try {
                $claudePluginId = Get-ClaudePluginId -Plugin $plugin -DefaultMarketplace $defaultMarketplace
            }
            catch {
                # Already reported by InstallOrUpdate-ClaudePlugin.
            }

            Add-Result -Type 'plugin' -HostName $HostName -Name ([string]$plugin.name) -Enabled (Get-EntryEnabled -Entry $plugin -HostName $HostName) -Status $status -VersionKey $claudePluginId

            if ($stopRequested) {
                break
            }

            $claudePermissions = Get-ObjectPropertyValue -Object $plugin -Name 'claudePermissions' -Default $null
            if ($null -ne $claudePermissions -and $status -ne 'failed' -and (Get-EntryEnabled -Entry $plugin -HostName $HostName)) {
                $settingsPath = Get-ClaudeSettingsPath
                Write-Host "  Merging permissions into $settingsPath"
                try {
                    $status = Merge-ClaudePermissions -Path $settingsPath -Allow @(Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $claudePermissions -Name 'allow' -Default $null)) -Deny @(Get-ConfigArray -Value (Get-ObjectPropertyValue -Object $claudePermissions -Name 'deny' -Default $null))
                }
                catch {
                    $status = 'failed'
                    Write-Error $_
                }

                Add-Result -Type 'permissions' -HostName $HostName -Name ([string]$plugin.name) -Enabled $true -Status $status

                if ($stopRequested) {
                    break
                }
            }
        }

        if (-not $stopRequested) {
            try {
                $repositoryOutcomes = @(Remove-ClaudeRepositoryPluginDuplicates -Cli $claudeCli)
            }
            catch {
                $repositoryOutcomes = @([PSCustomObject]@{ Id = 'repository-level installs'; Status = 'failed' })
                Write-Error $_
            }

            foreach ($outcome in $repositoryOutcomes) {
                Add-Result -Type 'plugin' -HostName $HostName -Name $outcome.Id -Enabled $true -Status $outcome.Status
            }
        }
    }
}

Update-ClaudeHostPlugins -HostName 'claude' -Plugins $claudePlugins
if (@($herdrPlugins).Count -gt 0) {
    Write-Host ''
    Write-Host "##### herdr: $herdrConfigDir #####"
    Invoke-WithClaudeConfigDir -Path $herdrConfigDir -Action { Update-ClaudeHostPlugins -HostName 'herdr' -Plugins $herdrPlugins }
}

if (-not $stopRequested -and @($sharedServers).Count -gt 0) {
    $installedTools = Get-InstalledDotNetTools

    foreach ($server in $sharedServers) {
        try {
            $status = InstallOrUpdate-McpServer -InstalledTools $installedTools -Server $server
        }
        catch {
            $status = 'failed'
            Write-Error $_
        }

        $serverName = [string](Get-ObjectPropertyValue -Object $server -Name 'name' -Default '')
        $displayName = [string]$server.packageId
        if (-not [string]::IsNullOrWhiteSpace($serverName)) {
            $displayName = "$serverName ($displayName)"
        }

        Add-Result -Type 'mcp-server' -HostName 'shared' -Name $displayName -Enabled ([bool]$server.enabled) -Status $status -VersionKey ([string]$server.packageId)

        if ($stopRequested) {
            break
        }
    }
}

# Registers the MCP servers in the Claude config folder in effect.
function Register-ClaudeHostMcpServers {
    param(
        [Parameter(Mandatory = $true)]
        [string]$HostName,

        [object[]]$Servers = @(),

        # The herdr account, shown behind the server's name.
        [string]$Account = ''
    )

    if ($stopRequested -or $null -eq $claudeCli) {
        return
    }

    $suffix = if ([string]::IsNullOrWhiteSpace($Account)) { '' } else { " ($Account)" }
    foreach ($server in $Servers) {
        try {
            $status = Register-ClaudeMcpServer -Cli $claudeCli -Server $server -HostName $HostName
        }
        catch {
            $status = 'failed'
            Write-Error $_
        }

        Add-Result -Type 'mcp-server' -HostName $HostName -Name ([string](Get-ObjectPropertyValue -Object $server -Name 'name' -Default (Get-ObjectPropertyValue -Object $server -Name 'packageId' -Default '')) + $suffix) -Enabled (Get-EntryEnabled -Entry $server -HostName $HostName) -Status $status

        if ($stopRequested) {
            break
        }
    }
}

Register-ClaudeHostMcpServers -HostName 'claude' -Servers $claudeServers
if (@($herdrServers).Count -gt 0) {
    foreach ($accountDir in $herdrAccountDirs) {
        Write-Host ''
        Write-Host "##### herdr account: $accountDir #####"
        Invoke-WithClaudeConfigDir -Path $accountDir -Action { Register-ClaudeHostMcpServers -HostName 'herdr' -Servers $herdrServers -Account (Split-Path -Path $accountDir -Leaf) }
    }
}

$npmTools = @($cliTools | Where-Object { -not [string]::IsNullOrWhiteSpace([string](Get-ObjectPropertyValue -Object $_ -Name 'npmPackage' -Default '')) })
$dotnetCliTools = @($cliTools | Where-Object { -not [string]::IsNullOrWhiteSpace([string](Get-ObjectPropertyValue -Object $_ -Name 'dotnetTool' -Default '')) })
$selfUpdatingTools = @($cliTools | Where-Object { -not [string]::IsNullOrWhiteSpace([string](Get-ObjectPropertyValue -Object $_ -Name 'command' -Default '')) })

if (-not $stopRequested) {
    foreach ($tool in $selfUpdatingTools) {
        try {
            $status = InstallOrUpdate-SelfUpdatingTool -Tool $tool
        }
        catch {
            $status = 'failed'
            Write-Error $_
        }

        $commandPath = Resolve-ConfiguredPath -Path ([string](Get-ObjectPropertyValue -Object $tool -Name 'command' -Default ''))
        Add-Result -Type 'cli-tool' -HostName 'native' -Name ([string](Get-ObjectPropertyValue -Object $tool -Name 'name' -Default $commandPath)) -Enabled ([bool](Get-ObjectPropertyValue -Object $tool -Name 'enabled' -Default $false)) -Status $status -Version (Get-SelfUpdatingToolVersion -Command $commandPath)

        if ($stopRequested) {
            break
        }
    }
}

if (-not $stopRequested -and @($dotnetCliTools).Count -gt 0) {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Write-Warning "The 'dotnet' CLI command was not found in PATH; skipping .NET CLI tools."
    }
    else {
        $installedCliDotNetTools = Get-InstalledDotNetTools

        foreach ($tool in $dotnetCliTools) {
            try {
                $status = InstallOrUpdate-DotNetCliTool -InstalledTools $installedCliDotNetTools -Tool $tool
            }
            catch {
                $status = 'failed'
                Write-Error $_
            }

            $packageId = [string](Get-ObjectPropertyValue -Object $tool -Name 'dotnetTool' -Default '')
            Add-Result -Type 'cli-tool' -HostName 'dotnet' -Name ([string](Get-ObjectPropertyValue -Object $tool -Name 'name' -Default $packageId)) -Enabled ([bool](Get-ObjectPropertyValue -Object $tool -Name 'enabled' -Default $false)) -Status $status -VersionKey $packageId

            if ($stopRequested) {
                break
            }
        }
    }
}

$npmCli = $null
if (-not $stopRequested -and @($npmTools).Count -gt 0) {
    $npmCli = Get-NpmCli
    if ($null -eq $npmCli) {
        Write-Warning "The 'npm' CLI command was not found in PATH; skipping npm CLI tools."
    }
    else {
        $installedNpmPackages = Get-NpmGlobalPackageVersions -Npm $npmCli

        foreach ($tool in $npmTools) {
            try {
                $status = InstallOrUpdate-NpmTool -Npm $npmCli -InstalledPackages $installedNpmPackages -Tool $tool
            }
            catch {
                $status = 'failed'
                Write-Error $_
            }

            $package = [string](Get-ObjectPropertyValue -Object $tool -Name 'npmPackage' -Default '')
            Add-Result -Type 'cli-tool' -HostName 'npm' -Name ([string](Get-ObjectPropertyValue -Object $tool -Name 'name' -Default $package)) -Enabled ([bool](Get-ObjectPropertyValue -Object $tool -Name 'enabled' -Default $false)) -Status $status -VersionKey $package

            if ($stopRequested) {
                break
            }
        }
    }
}

function Show-Results {
    # Versions are read once, after every install ran, so they reflect what is on disk now.
    $copilotVersions = @{}
    $claudeVersions = @{}
    $herdrVersions = @{}
    $dotnetVersions = @{}
    $npmVersions = @{}

    try {
        if ($null -ne $copilotCli -and @($results | Where-Object { $_.Host -eq 'copilot' }).Count -gt 0) {
            $copilotVersions = Get-CopilotPluginVersions -Cli $copilotCli
        }

        if ($null -ne $claudeCli -and @($results | Where-Object { $_.Host -eq 'claude' -and $_.Type -eq 'plugin' }).Count -gt 0) {
            foreach ($entry in (Get-InstalledClaudePlugins -Cli $claudeCli).GetEnumerator()) {
                $claudeVersions[$entry.Key] = [string](Get-ObjectPropertyValue -Object $entry.Value -Name 'version' -Default '')
            }
        }

        if ($null -ne $claudeCli -and @($results | Where-Object { $_.Host -eq 'herdr' -and $_.Type -eq 'plugin' }).Count -gt 0) {
            $herdrInstalled = Invoke-WithClaudeConfigDir -Path $herdrConfigDir -Action { Get-InstalledClaudePlugins -Cli $claudeCli }
            foreach ($entry in $herdrInstalled.GetEnumerator()) {
                $herdrVersions[$entry.Key] = [string](Get-ObjectPropertyValue -Object $entry.Value -Name 'version' -Default '')
            }
        }

        if (@($results | Where-Object { $_.Host -eq 'shared' -or $_.Host -eq 'dotnet' }).Count -gt 0) {
            $dotnetVersions = Get-DotNetToolVersions
        }

        if ($null -ne $npmCli -and @($results | Where-Object { $_.Host -eq 'npm' }).Count -gt 0) {
            $npmVersions = Get-NpmGlobalPackageVersions -Npm $npmCli
        }
    }
    catch {
        Write-Warning "Could not read installed versions: $($_.Exception.Message)"
    }

    foreach ($result in $results) {
        if (-not [string]::IsNullOrWhiteSpace($result.Version) -or [string]::IsNullOrWhiteSpace($result.VersionKey)) {
            continue
        }

        $versions = switch ($result.Host) {
            'copilot' { $copilotVersions }
            'claude' { $claudeVersions }
            'herdr' { $herdrVersions }
            'shared' { $dotnetVersions }
            'dotnet' { $dotnetVersions }
            'npm' { $npmVersions }
            default { @{} }
        }

        if ($versions.ContainsKey($result.VersionKey)) {
            $result.Version = $versions[$result.VersionKey]
        }
    }

    $results | Select-Object Type, Host, Name, Enabled, Version, Status | Format-Table -AutoSize
}

if ($stopRequested) {
    Write-Host ''
    Write-Host 'Stopping because -ContinueOnError was not specified.'
    Show-Results
    exit 1
}

Write-Host ''
Write-Host "=== Summary (target: $Target) ==="
Show-Results

if ($results.Status -contains 'failed') {
    exit 1
}

exit 0
