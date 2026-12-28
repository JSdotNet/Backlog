using Backlog.DevPcs.Mcp;
using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Extensions;
using Backlog.Modules.DevPc.Mcp;
using Backlog.Modules.DevPc.UI.DevPcs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Backlog.DevPcs;

public static class MauiProgram
{
    /// <summary>The longest one read of the list from GitHub may take before the kept copy opens.</summary>
    private static readonly TimeSpan GitHubTimeout = TimeSpan.FromSeconds(20);

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));

        builder.Services.AddMauiBlazorWebView();
        builder.AddServiceDefaults();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        builder.Services.AddDevPcs(DevPcsFolders.ForCurrentUser(debug: IsDebug));
        builder.Services.AddSingleton<IDevPcsFolderPicker, WindowsFolderPicker>();
        builder.Services.AddSingleton<IDevPcsAppUpdate, WindowsAppUpdate>();
        builder.Services.AddSingleton<IBacklogLauncher, WindowsBacklogLauncher>();

        // Dev PCs' own MCP server (local ADR 0103 §6): the listener, and Settings' registration
        // of it in the user's Claude settings.
        builder.Services.AddSingleton<DevPcsMcpWorker>();
        builder.Services.AddSingleton<IDevPcsMcpServer>(sp => sp.GetRequiredService<DevPcsMcpWorker>());
        builder.Services.AddSingleton<IDevPcsClaudeRegistration>(sp => new DevPcsClaudeRegistration(
            sp.GetRequiredService<DevPcsFolders>(),
            DevPcsClaudeRegistration.UserClaudeConfigPath,
            // The port the listener has, which was read once; the settings' only while it has none.
            () => sp.GetRequiredService<IDevPcsMcpServer>().Address
                ?? DevPcsMcpServerRegistration.EndpointUri(sp.GetRequiredService<IDevPcsSettingsStore>().Load().McpPort)));

        var app = builder.Build();

        // A singleton whose first resolve binds the port: asked for here, or nothing listens.
        app.Services.GetRequiredService<DevPcsMcpWorker>();

        // Started here, not by a screen, so the checks run whichever screen is shown
        // (.devbook/domain/dev-pc-management/features.md#disk-space).
        app.Services.GetRequiredService<IDiskSpace>().Start();

        return app;
    }

    /// <summary>
    /// The app's services over <paramref name="folders"/> (local ADR 0103 §5): the list its settings
    /// name, read from GitHub with no credential or from a checkout, and the tools service that runs
    /// the CLIs over it with this PC's choices beside the settings.
    /// </summary>
    private static IServiceCollection AddDevPcs(this IServiceCollection services, DevPcsFolders folders)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(sp =>
        {
            var http = new HttpClient { Timeout = GitHubTimeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DevPCs");

            var logger = sp.GetService<ILogger<DevToolService>>();

            return DevPcsComposition.Create(folders, http, paths => new DevToolService(paths.CatalogPath, logger)
            {
                Pc = DevPcsComposition.ThisPc,
                PcConfigPath = paths.PcConfigPath
            });
        });

        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Folders);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Settings);
        services.AddSingleton<IDevToolService>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
        // The use cases the screens send (local ADR 0085 §6), over the IDevToolService above.
        services.AddDevPcModule();
        services.AddSingleton<IDevPcsToolList>(sp => sp.GetRequiredService<DevPcsComposition>().ToolService);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Import);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Preferences);
        services.AddSingleton(sp => sp.GetRequiredService<DevPcsComposition>().Guide);

        // The setup run on this PC: an administrator step in an elevated process of its own, its
        // output in a file under the app's folder, and a restart that opens the app after sign-in.
        services.AddSingleton<ISetupRun>(sp =>
        {
            var composition = sp.GetRequiredService<DevPcsComposition>();
            var time = sp.GetRequiredService<TimeProvider>();
            var runner = new WindowsSetupStepRunner(
                composition.ToolService,
                () => composition.ToolService.Current?.CatalogPath,
                new ElevatedStepRunner(composition.Folders.ElevatedFolder))
            {
                ThisPcPath = composition.Folders.PcConfigPath
            };

            return composition.SetupRun(runner, new WindowsSetupRestart(LaunchCommand(), time), new WingetCheck(), time);
        });

        // Disk space on this PC (local ADR 0103 §7): Windows' own drive readings, the worktree script the
        // list names, and the user's Claude and Copilot session logs for the in-use rule.
        services.AddSingleton<IDiskSpace>(sp => sp.GetRequiredService<DevPcsComposition>().DiskSpace(
            DriveSpaceReader.Instance,
            sp.GetRequiredService<DevPcsComposition>().WorktreeScript(),
            SessionLogTimes.ForCurrentUser(),
            sp.GetRequiredService<TimeProvider>()));

        // Docker through its own command, so the app carries no Docker client library; a Docker that does not
        // answer shows as a command past its deadline (.devbook/domain/dev-pc-management/features.md#docker-data).
        services.AddSingleton<IDockerSpace>(sp => sp.GetRequiredService<DevPcsComposition>().DockerSpace(
            new DockerCli(),
            sp.GetRequiredService<TimeProvider>()));

        return services;
    }

    /// <summary>
    /// How Windows opens this app at sign-in: through its package's app id when installed from the
    /// package, which has no path a person may start, else the executable itself.
    /// </summary>
    private static string LaunchCommand()
    {
#if WINDOWS
        try
        {
            var family = Windows.ApplicationModel.Package.Current.Id.FamilyName;
            return $"explorer.exe shell:AppsFolder\\{family}!App";
        }
        catch (InvalidOperationException)
        {
            // Not running from a package: a debug run started from its output folder.
        }
#endif
        return $"\"{Environment.ProcessPath}\"";
    }

#if DEBUG
    private const bool IsDebug = true;
#else
    private const bool IsDebug = false;
#endif
}
