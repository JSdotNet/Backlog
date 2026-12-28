using Backlog.DevPcs.WebHarness.Components;
using Backlog.DevPcs.WebHarness;
using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Extensions;
using Backlog.Modules.DevPc.Mcp;
using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.UI.Components.AppUpdate;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// The Dev PCs screens over a folder of this harness's own, under its content root, so a run
// touches neither the installed app's %LOCALAPPDATA%\DevPCs nor another worktree's
// (local ADR 0103 §5). The list is read for real, from GitHub or a checkout the person names;
// the tools service is the catalog-only one, which starts no process, so nothing is installed.
var folders = new DevPcsFolders(Path.Combine(builder.Environment.ContentRootPath, "obj", "local-development", DevPcsFolders.FolderName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(_ =>
{
    var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("DevPCs-harness");

    return DevPcsComposition.Create(
        folders,
        http,
        paths => DevToolService.CatalogOnly(paths.CatalogPath, DevPcsComposition.ThisPc, paths.PcConfigPath),
        // A folder URL: without its trailing slash the list's name would replace the last segment.
        builder.Configuration["Harness:GitHubBase"] is { Length: > 0 } gitHubBase ? new Uri(gitHubBase.TrimEnd('/') + "/") : null);
});

builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Folders);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Settings);
builder.Services.AddSingleton<IDevToolService>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
// The use cases the screens send (local ADR 0085 §6), over the IDevToolService above.
builder.Services.AddDevPcModule();
builder.Services.AddSingleton<IDevPcsToolList>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Import);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Preferences);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Guide);

// The same MCP server the app serves (local ADR 0103 §6), mapped on this harness's own port with
// the same Origin check and no bearer token, as Backlog's harness serves its own. Settings'
// registration writes a .claude.json of the harness's own, beside its folder, never the person's.
builder.Services.AddDevPcsMcpServer().WithHttpTransport();
builder.Services.AddSingleton<IDevPcsMcpServer, HarnessMcpServer>();
builder.Services.AddSingleton<IDevPcsClaudeRegistration>(sp => new DevPcsClaudeRegistration(
    folders,
    Path.Combine(folders.Root, "claude", ".claude.json"),
    () => sp.GetRequiredService<IDevPcsMcpServer>().Address ?? DevPcsMcpServerRegistration.EndpointUri(DevPcsSettings.DefaultMcpPort)));

// Settings' App updates and Backlog sections simulated (local ADR 0103 §1): Harness:AppUpdate:State is an
// AppUpdateAvailability, Harness:Backlog:Installed says whether Backlog is on this PC, and
// Harness:Backlog:OpenFails makes Open Backlog fail.
builder.Services.AddSingleton<IDevPcsAppUpdate>(sp => new SimulatedAppUpdate(
    builder.Configuration.GetValue("Harness:AppUpdate:State", AppUpdateAvailability.UpToDate),
    TimeSpan.FromMilliseconds(800),
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IBacklogLauncher>(new SimulatedBacklog(
    builder.Configuration.GetValue("Harness:Backlog:Installed", true),
    builder.Configuration.GetValue("Harness:Backlog:OpenFails", false)));

// A choice of this PC's own to look at in Settings: Harness:ThisPc:SwitchedOn names the rows, by key, that
// this PC switched on, by default a row the repository's list has off. Written once, so following the list
// is not undone by the next start.
if (!File.Exists(folders.PcConfigPath))
{
    foreach (var key in (builder.Configuration["Harness:ThisPc:SwitchedOn"] ?? "app:Atlassian.Sourcetree")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        await DevToolConfiguration.WriteEnabledOverrideAsync(folders.PathsFor(folders.ListCopyPath), key, enabled: true);
    }
}

// The setup run with its steps simulated: nothing is installed and nothing restarts. A row that
// needs a restart asks for one once; Harness:SetupRun:Fail names rows whose step fails, and
// Harness:SetupRun:WingetMissing shows the check without winget.
builder.Services.AddSingleton<ISetupRun>(sp =>
{
    var time = sp.GetRequiredService<TimeProvider>();
    var simulated = new SimulatedSetupSteps(
        time,
        TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Harness:SetupRun:StepMilliseconds", 800)),
        (builder.Configuration["Harness:SetupRun:Fail"] ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        wingetAvailable: !builder.Configuration.GetValue("Harness:SetupRun:WingetMissing", false));

    return sp.GetRequiredService<DevPcsComposition>().SetupRun(simulated, simulated, simulated, time);
});

// Disk space simulated (local ADR 0103 §1): the design's PC, with D: below its limit, worktrees that can
// go and stay, and one whose first removal fails. No script starts and nothing on this PC is deleted;
// a removal only changes the simulation. Harness:Disk:DelayMilliseconds is how long a listing or a
// removal takes. The limits are the harness's own Settings, so raising C:'s there shows two low drives.
builder.Services.AddSingleton<IDiskSpace>(sp =>
{
    var time = sp.GetRequiredService<TimeProvider>();
    var simulated = SimulatedDisk.Sample(
        time,
        TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Harness:Disk:DelayMilliseconds", 1200)));

    return sp.GetRequiredService<DevPcsComposition>().DiskSpace(simulated, simulated, simulated, time);
});

// Docker simulated beside the worktrees (local ADR 0103 §1): a developer's images, containers, volumes and
// build cache, so the Docker card can be tried without a Docker daemon; a clean-up only changes the simulation.
// Harness:Docker:State is Ready, NotInstalled or NotResponding; Harness:Docker:DelayMilliseconds is how long a
// read or a step takes.
builder.Services.AddSingleton<IDockerSpace>(sp =>
{
    var time = sp.GetRequiredService<TimeProvider>();
    var simulated = SimulatedDocker.Sample(
        time,
        TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Harness:Docker:DelayMilliseconds", 900)),
        builder.Configuration.GetValue("Harness:Docker:State", DockerState.Ready));

    return sp.GetRequiredService<DevPcsComposition>().DockerSpace(simulated, time);
});

var app = builder.Build();

app.Services.GetRequiredService<IDiskSpace>().Start();

// Before MapMcp, so no tool runs for a request from a page on another origin.
// The endpoint alone: the screens' own requests carry the origin they were opened on.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments(DevPcsMcpServerRegistration.EndpointPath),
    branch => branch.Use(async (context, next) =>
    {
        if (DevPcsMcpGuard.Check([.. context.Request.Headers.Origin], [], token: null) is not DevPcsMcpVerdict.Allowed)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(context);
    }));

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapMcp(DevPcsMcpServerRegistration.EndpointPath);

app.Run();
