# Developer PC setup (Windows)

This guide sets up a Windows PC for development, from the first sign-in to the AI tools. Every
step and every problem has a heading of its own, so a row of the tool list beside it,
`ai-tools.json`, can name the part that explains it in its `guideHeading`. The Dev PCs app shows
that part at the step, and when a step fails it shows the problems the step links to under
"When it fails".

Run the commands from this `.tools` folder in PowerShell. The scripts are in `scripts/`; each
takes its paths as parameters, with the Dev Drive `D:` as the default.

## Before you start

- A Windows 11 PC with local administrator rights.
- A stable internet connection.
- Your accounts for Microsoft 365, GitHub and the other development platforms you use.
- `winget`, which comes with App Installer on Windows 11.
- One to two hours, not counting large downloads.

## Windows

### Complete Windows onboarding

- Sign in with your primary account.
- Finish the privacy and device prompts.
- Rename the PC to your team's naming standard.

### Run Windows Update

- Open `Settings > Windows Update` and select `Check for updates`.
- Install every update and restart when asked.
- Repeat until no update is left.

When it fails, see [Windows Update keeps looping after a restart](#windows-update-keeps-looping-after-a-restart).

### Remove the manufacturer's software

- Open `Settings > Apps > Installed apps`.
- Uninstall the trial tools and promotional apps that came with the PC.
- Keep the drivers and hardware support tools.
- Restart once you are done.

### Turn on virtualization in the BIOS

WSL 2 and Docker need hardware virtualization. When `wsl --status` reports it as off, turn it on
in the BIOS or UEFI settings:

- Intel: enable VT-x, and VT-d when it is there.
- AMD: enable SVM (AMD-V).

When it fails, see [WSL reports that virtualization is off](#wsl-reports-that-virtualization-is-off).

### Create a Dev Drive

- Open `Settings > System > Storage > Advanced storage settings > Disks & volumes`.
- Create a Dev Drive for source code and package caches, `D:` in the rest of this guide.
- Prefer a partition of its own over a VHD; use a VHD or VHDX only when you cannot repartition.
- Size it at 150 GB at least, 250 to 500 GB for active development with SDKs, containers and
  caches. When unsure, start at 250 GB and watch it for two weeks.
- Keep a clear layout, such as `D:\Repos` for repositories and `D:\.cache` for package caches.
- Leave the package manager caches alone for now: a later step sets them, once the tools are
  installed.

### Turn on the Windows features for WSL 2

In an elevated PowerShell window, run:

```powershell
.\scripts\enable-wsl2prerequisites.ps1
```

It turns on Virtual Machine Platform, Windows Subsystem for Linux and Windows Hypervisor
Platform, and sets the hypervisor to start. It never restarts the PC itself: it ends with exit
code 3010 when Windows has to restart, and 0 when the features were on already. Restart Windows
afterwards. Then check WSL:

```powershell
wsl --update
wsl --version
wsl --status
```

When it fails, see [WSL reports that virtualization is off](#wsl-reports-that-virtualization-is-off) or [wslc is not found](#wslc-is-not-found).

### Create the worktree folders

```powershell
.\scripts\set-worktreefolders.ps1
```

It creates `D:\worktrees\claude`, the folder Claude Desktop keeps its worktrees in. Pass
`-DevDrive` for another drive. Install herdr creates `D:\worktrees\herdr`.

## Programs

### Apply the Windows Developer Configurations baseline

- Turn on WinGet configuration:

  ```powershell
  winget configure --enable
  ```

- When `winget configure` fails with an internal error in a non-elevated shell, install the
  VC++ redistributable once:

  ```powershell
  winget install Microsoft.VCRedist.2015+.x64
  ```

- Clone or download [`WindowsDeveloperConfig`](https://github.com/microsoft/WindowsDeveloperConfig)
  and run:

  ```powershell
  winget configure -f .\windows-dev-config\dev-config.winget --accept-configuration-agreements --disable-interactivity
  ```

- Expect one restart; sign in again and let it finish.

The baseline installs PowerShell 7, Git, the GitHub CLI, Visual Studio Code, WSL and Coreutils
for Windows. It does not install Node.js or the .NET SDK: the next two steps do.

When it fails, see [winget configure is not recognized](#winget-configure-is-not-recognized), [winget configure fails with an internal error](#winget-configure-fails-with-an-internal-error), [git is not installed or not on PATH](#git-is-not-installed-or-not-on-path) or [Coreutils commands behave differently in PowerShell](#coreutils-commands-behave-differently-in-powershell).

### Install the .NET SDK

```powershell
winget install Microsoft.DotNet.SDK.10
dotnet --version
```

Several SDK bands register under this one package id; winget reports the newest.

### Install Node.js

```powershell
winget install OpenJS.NodeJS.LTS
node --version
```

When a project wants a specific package manager (`npm`, `pnpm` or `yarn`), follow that project's
documentation.

### Set up Microsoft 365

- Install or confirm `Microsoft 365` apps, then sign in and finish the first-run activation.
- Set up [Outlook](https://www.microsoft.com/microsoft-365/outlook/email-and-calendar-software-microsoft-outlook),
  [Microsoft To Do](https://to-do.office.com/), [Microsoft Planner](https://planner.cloud.microsoft/)
  and [OneNote](https://www.onenote.com/download).
- Install and sign in to [Microsoft Teams](https://www.microsoft.com/microsoft-teams/download-app).
- Check that mail, calendar and chat synchronize.

When it fails, see [You cannot sign in to your work tools](#you-cannot-sign-in-to-your-work-tools).

### Install Visual Studio Code

Install [Visual Studio Code](https://code.visualstudio.com/download) when the baseline did not.

### Add Open with Code to Explorer

1. In the Visual Studio Code installer's `Additional Tasks`, turn on both Explorer options:
   `Add "Open with Code" action to Windows Explorer file context menu` and
   `Add "Open with Code" action to Windows Explorer directory context menu`.
2. When Visual Studio Code is already installed, run the installer again, choose `Modify` and
   turn on the same options.
3. Restart Windows Explorer.
4. On Windows 11 the item can sit under `Show more options`.

### Install the Visual Studio Code extensions

The tool list installs these: `.NET Install Tool`, `Aspire`, `Azure CLI Tools`,
`Azure Pipelines`, `C#`, `C# Dev Kit`, `Code Spell Checker`, `GitHub Pull Requests`,
`Markdown PDF`, `markdownlint`, `PlantUML`, `PowerShell` and `Prettier - Code formatter`.

### Install Visual Studio

Install Visual Studio 2026 Enterprise from
[Visual Studio Subscriptions](https://my.visualstudio.com/Downloads), or with winget:

```powershell
winget install Microsoft.VisualStudio.Enterprise
```

winget installs the installer shell only. Choose the workloads in the Visual Studio Installer;
that takes 20 to 60 minutes.

### Install SQL Server Management Studio

Install [SSMS](https://aka.ms/ssmsfullsetup), or `winget install Microsoft.SQLServerManagementStudio.22`.
Check that it connects to a SQL Server you expect.

### Install ReSharper

Only when your team uses it: install [ReSharper](https://www.jetbrains.com/resharper/download/),
activate its licence and check that it is visible and enabled in Visual Studio.

### Install the Visual Studio extensions

Install these from `Extensions > Manage Extensions`: `.github + MCP`,
`Open in Visual Studio Code`, `Output enhancer`, `PlantUML Editor`, `Rainbow Braces` and
`Visual Studio Snapshot Debugger`.

### Install the optional tools

Install these when you need them:

- [GitHub Desktop](https://desktop.github.com/download/)
- [Sourcetree](https://www.sourcetreeapp.com/)
- [Azure Storage Explorer](https://azure.microsoft.com/products/storage/storage-explorer/), and
  check that it reaches a subscription or storage account you expect.

### Install the Aspire CLI

```powershell
winget install Microsoft.Aspire
aspire --version
```

## Containers

### Install Docker Desktop

Run this after the restart the WSL 2 features asked for, in an elevated PowerShell window:

```powershell
.\scripts\install-dockerdesktop.ps1
```

The script:

- downloads the Docker Desktop installer and runs it quietly with the WSL 2 backend, unless
  Docker Desktop is installed already, and fails when the installer fails;
- writes `%USERPROFILE%\.wslconfig` with `memory=16GB`, `processors=8` and `swap=4GB`, first
  keeping any other `.wslconfig` as `.wslconfig.backup-<date>-<time>`; a file that already holds
  these limits is left alone, and `-SkipResourceConfig` leaves it alone too;
- creates the folder `D:\.docker` for Docker's disk image. It does not move the disk image there:
  the next step does that by hand.

Docker Desktop starts when you sign in; its icon in the system tray shows when it runs.

Docker Desktop needs a licence in larger organizations. Docker Engine inside WSL, or Podman, are
the alternatives; WSL containers (`wslc`) are a preview that is not on every PC yet.

When it fails, see [docker run hello-world fails](#docker-run-hello-world-fails).

### Move Docker's disk image to the Dev Drive

1. Open Docker Desktop's settings (the gear icon).
2. Go to `Settings > Resources > Advanced`.
3. Set `Disk image location` to `D:\.docker` and select `Apply & Restart`.

### Check the WSL 2 resource limits

- The limits are in `%USERPROFILE%\.wslconfig`. After a change, run `wsl --shutdown` and start
  `wsl` again.
- Inside WSL, `free -h` shows the memory and `nproc` the processors.

## Settings

### Put the package caches on the Dev Drive

```powershell
.\scripts\set-devdrivepackagecaches.ps1
```

It creates `D:\.cache\nuget` and `D:\.cache\npm`, points `NUGET_PACKAGES` and
`NUGET_HTTP_CACHE_PATH` at them and sets npm's cache. Pass `-CacheRoot` for another folder.
It needs npm, so install Node.js first. Restart the terminal and IDE, then run `dotnet restore`
and your JavaScript package restore in a test repository.

When it fails, see [The package caches are not set because npm is missing](#the-package-caches-are-not-set-because-npm-is-missing) or [Builds or package restores are slow](#builds-or-package-restores-are-slow).

### Configure Git

- Set your name and email:

  ```powershell
  git config --global user.name "<your name>"
  git config --global user.email "<your email>"
  ```

- Generate or import an SSH key, or use Git Credential Manager over HTTPS.
- Set the pull and rebase defaults:

  ```powershell
  git config --global rebase.autoStash true
  git config --global pull.rebase true
  ```

When it fails, see [Git cannot authenticate](#git-cannot-authenticate) or [git is not installed or not on PATH](#git-is-not-installed-or-not-on-path).

### Sign in to GitHub

```powershell
gh auth login
gh auth status
```

Add your SSH key to GitHub when you use one.

When it fails, see [Git cannot authenticate](#git-cannot-authenticate).

### Set up the shell and terminal

- Make PowerShell 7 the default profile in Windows Terminal.
- Add your profile aliases and prompt settings.

## AI tools

### Install Claude

```powershell
winget install Anthropic.Claude --installer-type exe
winget install Anthropic.ClaudeCode
claude --version
```

Sign in to Claude Desktop and to Claude Code (`claude`, then follow the sign-in).

### Point Claude Desktop at the worktree folder

In Claude Desktop, open `Settings > Claude Code` and set the worktree location to
`D:\worktrees\claude`. Sessions that already exist keep their old worktrees.

### Add a second Claude Desktop instance

Only when you keep two Claude accounts apart:

```powershell
.\scripts\setup-claude-instance.ps1 <instance name>
```

It creates a profile folder and a launcher under `D:\.claude-instances` (pass `-Root` for
another folder) and a desktop shortcut. `setup-claude-instance-root.ps1` does the same for a
desktop folder that sits directly under your user profile.

### Install the tools for watching videos

The `watch` plugin lets Claude read a video's captions and look at its frames. It needs Python
and yt-dlp; winget installs FFmpeg and Deno with yt-dlp:

```powershell
winget install Python.Python.3.14
winget install yt-dlp.yt-dlp
```

A setup run installs the plugin itself ([below](#install-the-plugins-and-mcp-servers)). Then open a new
terminal and set it to work on this PC only, from a video's own captions:

```powershell
$watch = ((claude plugin list --json | ConvertFrom-Json) | Where-Object id -eq 'watch@claude-video').installPath
python "$watch\skills\watch\scripts\setup.py" --engine local
python "$watch\skills\watch\scripts\setup.py" --backend none
```

### Install GitHub Copilot

- Install the Copilot CLI: `npm install -g @github/copilot`, then run `copilot` and sign in.
- In Visual Studio Code and Visual Studio, sign in to GitHub Copilot with your GitHub account.

### Install the plugins and MCP servers

A setup run in the Dev PCs app does this, once Claude Code, Git and Node.js are there. It takes one
step per plugin repository, which adds its marketplace and then its plugins, one step for the MCP
servers and one for the command-line tools under `cliTools`. A plugin that is off on this PC is taken
off again. The Copilot CLI is not in the list: install it by hand first when a plugin is on for
Copilot.

Afterwards the Overview updates them, one row or one repository at a time. Switching a command-line
tool off there removes its npm package or .NET tool; one with a command of its own you remove by
hand. The steps below do what those rows do not.

When it fails, see [A plugin, MCP server or command-line tool is not installed](#a-plugin-mcp-server-or-command-line-tool-is-not-installed) or [git is not installed or not on PATH](#git-is-not-installed-or-not-on-path).

`.\scripts\install-or-update-my-ai-tools.ps1` still does all of it at once. It is no longer a step,
and stays only until the steps have been compared with it on a real PC.

### Close the programs that lock plugin files

A plugin cannot be renewed while a program uses its files. Save your work, then run:

```powershell
.\scripts\stop-pluginprocesses.ps1
```

It ends Claude Desktop, Claude Code in every terminal, the Copilot CLI and the MCP servers that
run as .NET tools. The terminal or session you start it from stays open.

### Follow a renamed marketplace

```powershell
.\scripts\update-renamedmarketplaces.ps1
```

When Claude knows a marketplace under one of its `previousNames` in `ai-tools.json`, this replaces
it with the present one and installs its plugins again from there.

### Install the plugins for herdr

First name herdr's account folders in the Dev PCs app, under `Settings`. They belong to this PC, so
the list never names them. Then run:

```powershell
.\scripts\update-herdrplugins.ps1
```

It adds the marketplaces to each account, installs, updates and switches on the plugins that are on
for herdr, and uninstalls those that are off. A marketplace that got another source in the list is
added again from there, with its plugins on or off as they were.

It also registers the MCP servers that are on for herdr in each account, and again when the list has
another command, arguments or URL. A server that is off stays registered: to remove it,
run `claude mcp remove` with its name in that account. One that differs from the list and holds more,
such as an `env`, is left as it is and named in the output.

Dev PCs offers this step again when a plugin has a newer version or a server is missing. To see
a newer version in a private repository it needs the GitHub CLI (`gh`), signed in.

### Merge Claude's allow and deny rules

```powershell
.\scripts\merge-claudepermissions.ps1
```

It adds the rules under `claudePermissions` to Claude's `settings.json`, for each plugin that is
installed, and in each herdr account. It never takes a rule out. It needs PowerShell 7.

When it fails, see [Claude's rules wait for a plugin](#claudes-rules-wait-for-a-plugin).

### Remove plugins a project installs twice

```powershell
.\scripts\remove-duplicateprojectplugins.ps1
```

It uninstalls a plugin from a project when you already have it everywhere. That changes the
project's `.claude/settings.json`, so check for a change to commit or undo in that project.

### Clone the Backlog repository

```powershell
.\scripts\new-backlogcheckout.ps1
```

It clones the repository to `D:\Repos\Backlog`, which needs no sign-in because the repository is
public, and leaves a checkout that is already there as it is.

### Install herdr

```powershell
.\scripts\install-herdr.ps1
```

It installs the herdr app and herdr-core (`hc`), the mods and layouts the
[`herdr-ide` repository](https://github.com/JSdotNet/herdr-ide) pins in
`plugins/herdr-ide/mods.lock.json`, creates `D:\worktrees\herdr` and points herdr at it.

The mods come from the checkout at `D:\Repos\herdr-ide`; pass `-HerdrRoot` for another. The script
clones the public repository when there is no checkout, and leaves one that is there as it is: pull
it yourself, then run the script again, to install newer mods.

The script needs `sh` on PATH, from Git for Windows' `usr\bin` folder. On a new PC the first run
stops once herdr is installed, because herdr writes its settings file only when it first opens: open
the herdr app once, then run the script again.

When it fails, see [install-herdr says sh is not on PATH](#install-herdr-says-sh-is-not-on-path).

## Check the finished PC

```powershell
.\scripts\test-developerlaptopsetup.ps1
```

It checks the Dev Drive, the cache folders and settings, the worktree folders, `dotnet`, `git`,
herdr with its mods and worktree folder, and at least one container workflow, with
`docker run hello-world` when Docker is there. Pass `-DevDrive` and `-CacheRoot` for another drive, and
`-SkipDockerHelloWorld` or `-SkipContainerSmokeTest` to skip the container run. `-Step` with a
row's id, such as `-Step herdr`, checks that one step only: the Dev PCs app runs it as that row's
check.

Check by hand:

- `pwsh --version`, `gh --version` and `coreutils --version` answer.
- Windows Update has nothing pending.
- Office, Outlook and Teams are signed in and synchronize.
- The developer tools open without first-run errors.
- A sample repository clones, restores and builds.
- Right-clicking a folder in Explorer shows `Open with Code`.

When it fails, see [docker run hello-world fails](#docker-run-hello-world-fails).

## Upkeep

### Remove stale worktrees

Dev PCs watches the free space on C: and D: and offers the worktrees that can go once a drive runs
low. By hand, list them first; this removes nothing:

```powershell
.\scripts\clear-gitworktrees.ps1 -Root D:\ -Fetch
```

A worktree can go when it is clean and its branch is merged or gone from the remote. Those with
open changes, locked ones, unmerged ones and the records of worktrees on another PC stay. Then
remove the ones you choose, with `-WhatIf` first; each is checked again before it goes:

```powershell
.\scripts\clear-gitworktrees.ps1 -Root D:\ -Worktree D:\worktrees\claude\old-one -WhatIf
```

## Problems

### Windows Update keeps looping after a restart

- Run the checks under `Settings > System > Recovery` and try the updates again.
- Pause the updates once, resume them, then restart.

### winget configure is not recognized

- Run `winget configure --enable`.
- When it still fails, update App Installer from the Microsoft Store and try again.

### winget configure fails with an internal error

- Install the VC++ redistributable: `winget install Microsoft.VCRedist.2015+.x64`.
- Run the configuration again.

### You cannot sign in to your work tools

- Check your MFA enrollment and the device's compliance status.
- Sign in again under `Settings > Accounts > Access work or school`.

### Git cannot authenticate

- Create the SSH key again, or reset the Git Credential Manager entries.
- Check that you use the right account for the repository host.

### git is not installed or not on PATH

- Apply the Windows Developer Configurations baseline again.
- Close every terminal and IDE, then open a new PowerShell window.
- Run `git --version`; when it still fails, check that `Path` holds Git's folder.
- Run `.\scripts\test-developerlaptopsetup.ps1` again.

### docker run hello-world fails

- Start Docker Desktop and wait until it says Docker is running.
- Check WSL 2: `wsl --status` and `wsl -l -v`.
- Restart the stack: `wsl --shutdown`, then start Docker Desktop again.
- Sign in to Docker Desktop when your organization or the rate limits require it.
- Run `docker info`, then `docker run hello-world` again.
- Run `.\scripts\test-developerlaptopsetup.ps1` again.

### WSL reports that virtualization is off

- In an elevated PowerShell window, run `.\scripts\enable-wsl2prerequisites.ps1`.
- Restart Windows.
- When it persists, turn on virtualization in the BIOS and restart again.

### wslc is not found

- Check WSL first: `wsl --status` and `wsl --version`.
- When WSL is healthy and `wslc` is missing, the WSL containers preview has not reached this PC.
- Keep WSL updated with `wsl --update` and follow the WSL release notes.

### The package caches are not set because npm is missing

- Install Node.js, open a new PowerShell window and run
  `.\scripts\set-devdrivepackagecaches.ps1` again.

### install-herdr says sh is not on PATH

- Add Git for Windows' `usr\bin` folder, usually `C:\Program Files\Git\usr\bin`, to your user
  `Path`, open a new PowerShell window and run the script again.

### A plugin, MCP server or command-line tool is not installed

- The message names each one that failed and why. The others in the step were installed.
- `The Claude CLI was not found`: install Claude Code, or run its step first when you left it out.
- `Neither the copilot nor the gh CLI was found`: install the Copilot CLI by hand, as under
  `Install GitHub Copilot`.
- npm is not recognized: install Node.js, or run its step first when you left it out.
- A marketplace that cannot be added or refreshed: check your network and that you can open its
  repository on GitHub.
- Then try the step again. What is installed already stays.

### Claude's rules wait for a plugin

- The output names the plugin that is not installed, and the folder it is missing from.
- In Claude's own folder: its step was left out of the run, or the plugin was taken off since. Install
  it on the Dev PCs app's Overview.
- In a herdr account's folder: run the step `Plugins and MCP servers in herdr's accounts`.
- Then try the step again.

### Coreutils commands behave differently in PowerShell

- Read the alias and shell conflict notes in the Coreutils for Windows documentation.
- Use the command's full path or a shell-specific alias when needed.

### Builds or package restores are slow

- Check that the repositories and caches are on the Dev Drive.
- Check the antivirus exclusions your organization allows.

## References

- [`WindowsDeveloperConfig` repository](https://github.com/microsoft/WindowsDeveloperConfig)
- [`Coreutils for Windows` repository](https://github.com/microsoft/coreutils)
- [`WSL` repository](https://github.com/microsoft/wsl)
- [`Visual Studio` downloads](https://my.visualstudio.com/Downloads)
- [`Visual Studio Code` download](https://code.visualstudio.com/download)
- [`Docker Desktop for Windows`](https://www.docker.com/products/docker-desktop/)
- [`Aspire CLI` installation](https://aspire.dev/get-started/install-cli/)
- [`Claude Code` documentation](https://code.claude.com/docs)
- [`GitHub Copilot CLI`](https://github.com/github/copilot-cli)
