using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Foundry;

using Backlog.Aspire.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

// Cosmos DB — the replica store the sync service reads and writes (local ADR 0005).
// Deployed it is a serverless account provisioned by infra/sync/main.bicep; here it
// is the emulator, so the sync path builds and runs with no Azure account and no
// subscription cost.
//
// The database and all of its containers are declared so the local shape matches
// the deployed one: one database; `tasks` and `sessions` partitioned on /ownerId;
// `devices` and `pairingCodes` partitioned on /id, because their one hot read has
// only the document's own id in hand (see DeviceDocument). The TTLs and the
// sessions indexing policy are NOT expressed here — the emulator honours neither,
// and duplicating them would create a second place for them to drift from
// infra/sync/main.bicep, which is where ADR 0005 puts them.
// The vNext emulator, which RunAsEmulator selects since Aspire 13.6, rather than
// the classic one (RunAsClassicEmulator): it is the smaller image and it does not
// need its self-signed certificate trusted on the host first. Aspire leaves its
// Data Explorer off by default, so it is asked for explicitly. It is still not
// quick — the image is ~2.5 GB and a cold start takes a couple of minutes — which
// is why nothing below waits on it.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsEmulator(emulator => emulator
        .WithDataExplorer()
        // Persistent, so the container survives between AppHost runs and only the
        // first one on a machine pays that cold start.
        .WithLifetime(ContainerLifetime.Persistent)
        // Labelled with the orchestrator session's worktree, when it runs in one, so
        // its Clean Up removes this container with the worktree (WorktreeOwnership).
        .WithWorktreeLabel());

var cosmosDatabase = cosmos.AddCosmosDatabase("backlog");
cosmosDatabase.AddContainer("tasks", "/ownerId");
cosmosDatabase.AddContainer("sessions", "/ownerId");
cosmosDatabase.AddContainer("annotations", "/ownerId");
// Devbook subject state — a change proposal's, a decision record's, a debt record's —
// partitioned on the owner like the other replicas, with no TTL: a state is never deleted.
cosmosDatabase.AddContainer("devbookSubjects", "/ownerId");
// Each repository's factory configuration (local ADR 0081 §1), partitioned on the owner like
// the other replicas, with no TTL: a factory record is never deleted.
cosmosDatabase.AddContainer("factoryConfigurations", "/ownerId");
// Knowledge events and event series (local ADR 0050 §2), partitioned on the owner like the
// other replicas, with no TTL: an event is never deleted on the feed.
cosmosDatabase.AddContainer("knowledgeEvents", "/ownerId");
// Notifications and the replies to them (local ADR 0039), partitioned on the owner like
// the other replicas. Their TTLs — 30 days after a notification settles, and the reply
// backstop — are stamped per document and live only in the bicep, as the others do.
cosmosDatabase.AddContainer("notifications", "/ownerId");
cosmosDatabase.AddContainer("notificationReplies", "/ownerId");
cosmosDatabase.AddContainer("devices", "/id");
cosmosDatabase.AddContainer("pairingCodes", "/id");
// The remote connector's credentials (local ADR 0058 §8): its client's secret hash, its
// refresh tokens and a marker per revoked token family, partitioned on /id for the reason
// `pairingCodes` is. The tokens' and markers' TTLs are stamped per document and the
// indexing policy lives only in the bicep.
cosmosDatabase.AddContainer("connectorCredentials", "/id");
// Spent device assertion ids (local ADR 0058 §2), partitioned on /id for the reason
// `pairingCodes` is; their TTLs are stamped per document and live only in the bicep.
cosmosDatabase.AddContainer("assertionReplays", "/id");

// Azure Storage — the attachment store beside the replica (local ADR 0014). Deployed
// it is a storage account provisioned by infra/sync/main.bicep; here it is Azurite,
// so an upload and a download run end to end with no Azure account. One private
// blob container, `attachments`, created on startup, which is the connection the
// sync service reads. The 30-day lifecycle rule is NOT expressed here — Azurite runs
// no management policies — and lives only in the bicep, as the Cosmos TTLs do.
var attachments = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite
        // Persistent for the reason the Cosmos emulator is: it survives between
        // AppHost runs, and so does whatever a desktop has not fetched yet.
        .WithLifetime(ContainerLifetime.Persistent)
        .WithWorktreeLabel())
    .AddBlobContainer("attachments");

// Local Azure Foundry-compatible endpoint used only by Aspire development runs: the
// desktop harness's chat stand-in, and the transcription stand-in the sync service relays
// a phone's dictation to (local ADR 0045 §5). A harness, not a shipped channel — declared
// here rather than with the others below only because `sync` names it.
var azureFoundryTest = builder.AddDotnetProject("azure-foundry-test", "..\\..\\Harness\\Backlog.AzureFoundry.TestService\\Backlog.AzureFoundry.TestService.csproj");

// Sync service — the thin cloud-side sync layer (Azure Container Apps in production).
//
// Referenced, not waited on, and that is deliberate on both sides. The sync service
// answers 503 sync.replica_unavailable on its task endpoints until Cosmos is up, so it
// has something honest to say while the emulator starts; and mobile-web-harness waits
// on `sync`, so a WaitFor here would put a couple of minutes of container startup in
// front of an unrelated harness on every run. The attachment store is referenced
// the same way: until Azurite answers, the attachment routes say 503
// sync.attachment_store_unavailable rather than holding the service back.
//
// No Web PubSub, on purpose (local ADR 0039 §4). There is no emulator for it, and the nudge
// holds no data: with no hub configured the sync service's negotiate hands out no URL, and
// every desktop harness stays on its two-minute reply poll.
//
// The dictation relay (local ADR 0045) points at the Foundry stand-in above, with no
// credential: the stand-in takes none, and there is no key to send. Waited on, unlike the
// stores — it is a small process that is up in seconds, and a phone's first Cloud turn
// should not meet a 502 for it.
var sync = builder.AddDotnetProject("sync", "..\\..\\Modules\\Sync\\Backlog.Modules.Sync.Api\\Backlog.Modules.Sync.Api.csproj")
    .WithReference(cosmosDatabase)
    .WithReference(attachments);

// The stand-in is a harness, so a published service is never pointed at it: published, the
// endpoint stays unset and the route answers 503 until the deployment names a Foundry account.
if (!builder.ExecutionContext.IsPublishMode)
{
    sync.WithEnvironment("Modules__Sync__Transcription__Endpoint", azureFoundryTest.GetEndpoint("http"))
        .WithEnvironment("Modules__Sync__Transcription__Credential", "None")
        .WaitFor(azureFoundryTest);
}

// The connector's authorization server says who it is and which resource its tokens are for
// (local ADR 0058 §8). Ports are dynamic, so both come from the service's own endpoint rather
// than the Development default of http://localhost, which nothing would answer on.
// Published, the public origin is a parameter instead (SyncDeployment).
if (!builder.ExecutionContext.IsPublishMode)
{
    sync.WithEnvironment("Modules__Sync__Connector__Issuer", sync.GetEndpoint("http"))
        .WithEnvironment("Modules__Sync__Connector__Resource", ReferenceExpression.Create($"{sync.GetEndpoint("http")}/mcp"));
}

// The deployed service's settings, secrets, telemetry component and exception alert, as
// AppHost parameters and resources (org ADR 0002). Publish mode only; SyncDeployment says why.
builder.AddPublishedSyncSettings(sync);

// --- Test harnesses (src/Harness/) ---------------------------------------
// The projects below are NOT shipped channels. They are development-only hosts
// and local doubles so Aspire and Playwright can exercise app behavior without
// deploying cloud dependencies or MAUI heads. (azure-foundry-test is one of them,
// declared above because `sync` references it.)

// Foundry Local — a real small model on this machine, beside the stand-in above
// rather than instead of it. The two answer different questions: the harness is
// deterministic and always there, this one is what the app actually meets.
//
// Registered only where it can run. WithExplicitStart is on it as well, but it is
// not what holds it back and cannot be: registering this unconditionally on a
// machine without the CLI was tried, and RunAsFoundryLocal launched `foundry` as
// the app model came up — the resource sat at FailedToStart from the first second
// of every run, carrying no start command of its own, while every other resource
// came up healthy around it. A permanently red resource is exactly what this
// repository tells a QA orchestration to read as a broken startup, so the guard is
// what keeps a run honest. AddFoundry also brings Azure provisioning in with it,
// and that is not something to add to a run that was never going to reach a model.
//
// The cost is an app model that differs per machine, which is why the README table
// and both orchestration briefs say so rather than listing a resource most runs
// never show.
if (IsOnPath("foundry"))
{
    // AddDeployment returns a resource of its own rather than the Foundry resource
    // it hangs off, so the WithExplicitStart above does not reach it: without the
    // second one the deployment carries no explicit-start annotation at all. Whether
    // the CLI launch described above pre-empts that anyway is unverified — no machine
    // in the run that wrote this had `foundry` on PATH — but an unannotated resource
    // is not the shape this registration intends in either case.
    builder.AddFoundry("foundry-local")
        .RunAsFoundryLocal()
        .WithExplicitStart()
        .AddDeployment("chat", FoundryModel.Local.Phi4)
        .WithExplicitStart();
}

static bool IsOnPath(string command)
{
    // The bare name counts on a Unix host; on Windows only the PATHEXT variants do.
    var names = (Environment.GetEnvironmentVariable("PATHEXT") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(extension => command + extension)
        .Prepend(command);

    return (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .SelectMany(folder => names.Select(name => Path.Combine(folder, name)))
        .Any(File.Exists);
}

// Desktop UI in the browser: hosts Backlog.Desktop.UI, the same components the
// MAUI Blazor Hybrid desktop head renders in its WebView.
//
// It also carries the reset-local-data command, because this is the resource that
// reads the local store. The blast radius is wider than this run: every git
// worktree of this repository resolves to the same per-user workspace, so a reset
// here is felt by every session running beside it. That is why it is a command
// someone chooses rather than anything a start does.
//
// The folder is resolved once here, as the app model is built, so the confirmation
// can name the folder the reset would actually delete from. That is not always the
// default one: the settings screen accepts any rooted path and persists it, and a
// dialog promising `Backlog.Debug` while the command deletes a real backlog is
// worse than no dialog at all. Run re-resolves and refuses if the two have parted.
var resetRoot = LocalDataReset.ResolveRoot();

// The surface the shell was last showing. It lives beside the harness rather than in
// the workspace, so it is resolved separately — and it is this worktree's own, which
// is why the confirmation below keeps it apart from the shared workspace it names.
var resetShellNavigation = LocalDataReset.ResolveShellNavigation(builder.AppHostDirectory);

var desktopWebHarness = builder.AddDotnetProject("desktop-web-harness", "..\\..\\Harness\\Backlog.Desktop.WebHarness\\Backlog.Desktop.WebHarness.csproj")
    .WithReference(sync)
    .WithReference(azureFoundryTest)
    .WithEnvironment("BACKLOG_AZURE_FOUNDRY_LOCAL_ENDPOINT", azureFoundryTest.GetEndpoint("http"))
    .WaitFor(azureFoundryTest)
    // Every frontend sends its browser console, errors and network failures to the
    // dashboard (org ADR 0002), so a run reads them beside the server's own logs.
    .WithBrowserLogs()
    .WithCommand(
        "reset-local-data",
        "Reset local data",
        context => Task.FromResult(LocalDataReset.Run(context, resetRoot, resetShellNavigation)),
        commandOptions: new CommandOptions
        {
            Description = "Removes the task database, the workspace settings, and the surface the shell was last "
                          + "showing, returning the local store to first-run state.",
            ConfirmationMessage = $"Delete the task database and the workspace settings in {resetRoot}? Every git "
                                  + "worktree of this repository shares this workspace, so every session on this "
                                  + "machine is reset with it. This harness also forgets the surface it was last "
                                  + $"showing ({resetShellNavigation}), which is this worktree's alone."
        });

// A workspace of this run's own instead of the shared one, for QA on a seeded or
// old-shape workspace: forwarded only when this AppHost was started with it, so a
// plain run keeps the shared workspace. The reset command above still names and
// clears the shared one.
if (Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_WORKSPACE_PATH") is { Length: > 0 } desktopWorkspacePath)
{
    desktopWebHarness.WithEnvironment("BACKLOG_DESKTOP_WORKSPACE_PATH", desktopWorkspacePath);
}

// Mobile UI in the browser. The Android head needs an emulator, so this harness
// hosts the same Razor components (Backlog.Mobile.UI) at phone width.
//
// It carries the forget-pairing command: the harness keeps its device credential and
// outbox in its own obj/local-development, so this one touches this worktree alone.
var phoneState = PhonePairingReset.ResolveState(builder.AppHostDirectory);

builder.AddDotnetProject("mobile-web-harness","..\\..\\Harness\\Backlog.Mobile.WebHarness\\Backlog.Mobile.WebHarness.csproj")
    .WithReference(sync)
    .WaitFor(sync)
    .WithBrowserLogs()
    .WithCommand(
        "forget-pairing",
        "Forget pairing",
        context => PhonePairingReset.RunAsync(context, phoneState),
        commandOptions: new CommandOptions
        {
            Description = "Stops the harness, removes its device credential, its outbox database and its staged "
                          + "talk notes, and starts it again as a phone that was never paired.",
            ConfirmationMessage = $"Remove the phone's pairing and its outbox in {phoneState}? Captures it has not "
                                  + "sent yet are lost. Only this worktree's harness is affected."
        });

// Component storybook: the shared Backlog.UI.Components library on its own, with
// no application or sync dependency, so the components can be reviewed and
// Playwright-driven independently of the app.
builder.AddDotnetProject("ui-storybook", "..\\..\\Harness\\Backlog.UI.Storybook\\Backlog.UI.Storybook.csproj")
    .WithBrowserLogs();

// --- Shipped channels (src/App) ---------------------------------------------

// Desktop channel — .NET MAUI Blazor Hybrid (Windows). Registered so it shows up in
// the app model, but never auto-started: launch it from the dashboard or the IDE.
//
// A process running `dotnet run`, not AddDotnetProject. Aspire 17 builds every
// AddDotnetProject resource in one traversal before any of them starts, explicit-start
// ones included, so a head registered that way is built on every run and a machine
// without the MAUI workload starts nothing at all. As a process it builds when it is
// started, the way mobile-android below does.
builder.AddExecutable(
        "desktop",
        "dotnet",
        "..\\..\\App\\Backlog.Desktop",
        "run", "--project", "Backlog.Desktop.csproj")
    .WithReference(sync)
    .WithExplicitStart();

// Mobile channel — .NET MAUI Blazor Hybrid (Android), deployed and launched on an
// already-running emulator or attached device through the MSBuild Run target.
//
// The target framework and the device used to be pinned in the argument list, so
// running the head anywhere else meant editing this file. Aspire 13.5 resource
// commands take arguments, so both are chosen in the dashboard instead and read
// on the next start of the resource.
var mobileTargetFramework = "net11.0-android";
var mobileDevice = "";

builder.AddExecutable(
        "mobile-android",
        "dotnet",
        "..\\..\\App\\Backlog.Mobile",
        "build", "Backlog.Mobile.csproj", "-t:Run")
    .WithArgs(context =>
    {
        context.Args.Add("-f");
        context.Args.Add(mobileTargetFramework);

        // Left off entirely when no device was named, so MSBuild keeps its own
        // default of "the only attached device".
        if (!string.IsNullOrWhiteSpace(mobileDevice)) context.Args.Add($"-p:AdbTarget=-s {mobileDevice}");
    })
    .WithEnvironment("BACKLOG_SYNC_URL", sync.GetEndpoint("http"))
    .WithCommand(
        "set-run-target",
        "Set run target",
        context =>
        {
            // GetString answers null when the dialog sent no value for an input.
            // The framework is Required so it should always arrive, but a null
            // assigned here would reach context.Args as a null argument on the next
            // start; keeping the previous choice fails the safe way instead.
            var chosenFramework = context.Arguments.GetString("targetFramework");
            if (!string.IsNullOrWhiteSpace(chosenFramework)) mobileTargetFramework = chosenFramework;

            mobileDevice = context.Arguments.GetString("device") ?? "";

            return Task.FromResult(CommandResults.Success(
                $"Next start builds {mobileTargetFramework}"
                + (string.IsNullOrWhiteSpace(mobileDevice) ? "." : $" on {mobileDevice}.")));
        },
        commandOptions: new CommandOptions
        {
            Description = "Chooses the head and the device the next start deploys to.",
            Arguments =
            [
                new InteractionInput
                {
                    Name = "targetFramework",
                    Label = "Target framework",
                    InputType = InputType.Choice,
                    Required = true,
                    AllowCustomChoice = true,
                    Value = mobileTargetFramework,
                    Options = [KeyValuePair.Create("net11.0-android", "Android (net11.0-android)")]
                },
                new InteractionInput
                {
                    Name = "device",
                    Label = "Device serial",
                    Description = "An `adb devices` serial, such as emulator-5554. Leave empty for the only "
                                  + "attached device.",
                    InputType = InputType.Text,
                    Required = false,
                    Value = mobileDevice
                }
            ]
        })
    .WithExplicitStart();

// The same Android head, registered through Aspire.Hosting.Maui rather than as a
// process. That resource knows how to bring an emulator up and how to point the
// head's telemetry back at the dashboard, which the MSBuild Run target cannot;
// the executable above is still the shorter path to an already-attached device,
// so both are registered and both start on demand.
//
// The emulator reaches the developer machine over its own loopback, not this one,
// so sync is published through a tunnel before the head can see it at all. That
// takes both halves of the reference: the tunnel is told which endpoints to open
// a port for, and the head is told to resolve sync through the tunnel rather than
// through localhost. Without the first half the tunnel forwards nothing and the
// head's reference has no tunnel endpoint to resolve.
//
// The tunnel needs the `devtunnel` CLI and an account, so it starts on demand
// like the head does. Start it first: referencing a tunnel holds the referencing
// resource until the tunnel's endpoint is allocated, so starting the head on its
// own waits for a tunnel nobody started.
var mobileTunnel = builder.AddDevTunnel("mobile-tunnel")
    .WithReference(sync)
    .WithAnonymousAccess()
    .WithExplicitStart();

// AddMauiProject registers a parent container that builds nothing on its own —
// builds are deferred until one of its platform children starts. AddAndroidEmulator
// is what adds that child, and it returns the child rather than the parent, so the
// reference, the telemetry tunnel and the dashboard's start button all belong to it
// and not to `mobile-maui`. Aspire names it after the parent, so the resource that
// actually appears in the dashboard is `mobile-maui-android-emulator` — which is the
// name README.md and both orchestration briefs give, and the reason this variable is
// not called `mobileMaui`.
var mobileAndroidEmulator = builder
    .AddMauiProject("mobile-maui", "..\\..\\App\\Backlog.Mobile\\Backlog.Mobile.csproj")
    .AddAndroidEmulator()
    .WithReference(sync, mobileTunnel)
    .WithExplicitStart();

// Telemetry from the head takes a second tunnel, and WithOtlpDevTunnel resolves
// the dashboard's OTLP port while the app model is being built rather than when
// the head starts. Every endpoint in this repository binds localhost:0 so parallel
// worktree runs never collide, and port 0 is not a port it can forward: it throws,
// and it takes the whole AppHost down with it — including every resource that has
// nothing to do with the Android head. So it is added only when a run pins that
// port, which a run that wants telemetry off the emulator has to do anyway.
// It goes on the platform child, not the parent: WithOtlpDevTunnel configures the
// resource that runs the head, which is the emulator.
if (HasFixedDashboardOtlpPort()) mobileAndroidEmulator.WithOtlpDevTunnel();

bool HasFixedDashboardOtlpPort() =>
    new[] { "ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL", "DOTNET_DASHBOARD_OTLP_ENDPOINT_URL" }
        .Select(key => builder.Configuration[key])
        .Any(url => Uri.TryCreate(url, UriKind.Absolute, out var endpoint) && endpoint.Port > 0);

// IDE channel — VS Code extension. The watch build keeps out/extension.js current.
builder.AddExecutable("ide-vscode-build", "npm", "..\\..\\App\\Backlog.Ide.VsCode", "run", "watch")
    .WithExplicitStart();

// Launches a VS Code Extension Development Host with the extension side-loaded.
builder.AddExecutable(
        "ide-vscode-host",
        "code",
        "..\\..\\App\\Backlog.Ide.VsCode",
        "--extensionDevelopmentPath=.", "--new-window", ".")
    .WithExplicitStart();

builder.Build().Run();
