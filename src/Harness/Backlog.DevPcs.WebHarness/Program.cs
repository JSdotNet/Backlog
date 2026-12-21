using Backlog.DevPcs.WebHarness.Components;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Adapters;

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
builder.Services.AddSingleton<IDevPcsToolList>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Import);
builder.Services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Preferences);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
