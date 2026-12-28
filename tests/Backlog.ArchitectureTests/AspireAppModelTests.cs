using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// What the Aspire app model registers, read as text.
///
/// <para>No test tests the AppHost project itself: nothing asserts on its types or
/// annotations, and below the black-box levels nothing references
/// <c>src/Aspire/Backlog.Aspire.AppHost</c> (<c>.agents/rules/testing.md</c>). A
/// closed-box test may start it — <c>tests/Backlog.Aspire.EndToEndTests</c> through
/// <c>Aspire.Hosting.Testing</c>'s <c>DistributedApplicationTestingBuilder</c>,
/// <c>tests/Backlog.EndToEndTests</c> through the Aspire CLI — and observe what the
/// running app does. So the rules that matter about the app model as written —
/// which resources exist, which of them may start by themselves, and what the
/// documentation claims about the host — are asserted the way
/// <see cref="ProcessLaunchTests"/> asserts its rule: by reading the source.</para>
///
/// <para>A source scan cannot prove the app model <em>runs</em>; that takes a
/// closed-box test starting the AppHost. What it can do is stop the two failures a
/// green build and a green suite both miss: a resource quietly gaining an automatic
/// start it must not have, and prose that goes on describing the host the way it
/// used to be.</para>
/// </summary>
public class AspireAppModelTests
{
    private const string AppHost = "Backlog.Aspire.AppHost";

    private static readonly string[] AppHostProject = ["src", "Aspire", AppHost, AppHost + ".csproj"];

    private static readonly string[] AppModel = ["src", "Aspire", AppHost, "Program.cs"];

    private static readonly string[] LocalDataResetSource = ["src", "Aspire", AppHost, "LocalDataReset.cs"];

    /// <summary>The Aspire hosting packages this AppHost adds on top of
    /// <c>Aspire.Hosting.AppHost</c>. Each has to move with it: the two preview
    /// ones ship one build per Aspire release, and mixing releases fails when the
    /// host starts rather than when it restores.</summary>
    private static readonly string[] AspireHostingPackages =
        ["Aspire.Hosting.Browsers", "Aspire.Hosting.Maui", "Aspire.Hosting.DevTunnels", "Aspire.Hosting.Dotnet"];

    /// <summary>The MAUI heads. A <c>ProjectReference</c> to one of them makes the
    /// AppHost build resolve <c>net11.0-android</c>, which it cannot, so every
    /// registration that names a head names it by path.</summary>
    private static readonly string[] MauiHeads = ["Backlog.Mobile", "Backlog.Desktop", "Backlog.DevPcs"];

    /// <summary>The procedures a flow run reads before it touches the running app:
    /// the <c>run</c> recipe for how the app starts and what healthy looks like,
    /// <c>diagnose</c> for how its logs and traces are queried.</summary>
    private static readonly string[][] RuntimeProcedures =
    [
        [".claude", "skills", "run-backlog", "SKILL.md"],
        [".agents", "skills", "diagnose.md"],
    ];

    [Fact]
    public void The_apphost_opts_in_to_the_aspire_cli_bundle()
    {
        var value = Csproj().Descendants("AspireUseCliBundle").Select(element => element.Value).SingleOrDefault();

        Assert.Equal("true", value, ignoreCase: true);
    }

    /// <summary>
    /// ASPIRE010 is the advisory for staying opted out. Silencing it while opted in
    /// silences nothing today — but it reads as a standing decision to stay out,
    /// and the next advisory to arrive under that code would be swallowed with it.
    /// </summary>
    [Fact]
    public void Nothing_in_the_apphost_still_silences_the_cli_bundle_advisory()
    {
        var suppressed = string.Join(";", Csproj().Descendants("NoWarn").Select(element => element.Value));

        Assert.DoesNotContain("ASPIRE010", suppressed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The technology graph states the opt-out in prose, where no build
    /// step can notice it going stale.</summary>
    [Fact]
    public void The_technology_chapter_no_longer_claims_the_apphost_is_opted_out()
    {
        var chapter = File.ReadAllText(RepositoryRoot.File(".devbook", "tech", "shared.md"));

        Assert.DoesNotContain("AspireUseCliBundle=false", chapter, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AspireUseCliBundle=true", chapter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Org ADR 0002: a version is declared in
    /// <c>Directory.Packages.props</c> once, and a project file names the package
    /// only.</summary>
    [Fact]
    public void Every_apphost_package_takes_its_version_from_central_package_management()
    {
        var declared = PackageVersions();
        var references = Csproj().Descendants("PackageReference").ToList();

        Assert.NotEmpty(references);

        foreach (var reference in references)
        {
            var name = (string?)reference.Attribute("Include") ?? "";

            Assert.True(
                reference.Attribute("Version") is null,
                $"{name} pins its own version in {AppHost}.csproj. Versions are declared centrally in "
                + "Directory.Packages.props (org ADR 0002); a project-local Version is an exception that "
                + "has to be justified with a comment.");

            Assert.True(
                declared.ContainsKey(name),
                $"{name} is referenced by {AppHost}.csproj but has no PackageVersion entry in "
                + "Directory.Packages.props, so the restore has no version to resolve.");
        }
    }

    /// <summary>
    /// The Browsers and MAUI hosting packages ship as previews stamped with the
    /// Aspire release they were built for, and DevTunnels ships as a stable build
    /// of the same release. Pinning the exact build here would make the next Aspire
    /// bump fail on a version string rather than on a mismatch; what has to hold is
    /// that all of them move together.
    /// </summary>
    [Fact]
    public void Every_aspire_hosting_package_tracks_the_apphost_release()
    {
        var declared = PackageVersions();
        var aspire = declared["Aspire.Hosting.AppHost"];

        foreach (var package in AspireHostingPackages)
        {
            Assert.True(
                declared.TryGetValue(package, out var version),
                $"{package} has no PackageVersion entry in Directory.Packages.props.");

            Assert.True(
                Release(version!) == Release(aspire),
                $"{package} is declared as {version} while Aspire.Hosting.AppHost is {aspire}. An Aspire "
                + "hosting package built for another release binds against a different Aspire.Hosting "
                + "than the AppHost resolves, which fails when the host starts rather than when it "
                + "restores.");
        }
    }

    [Fact]
    public void The_apphost_takes_no_project_reference_to_a_maui_head()
    {
        var referenced = Repository
            .ReferencedProjectNames(new FileInfo(RepositoryRoot.File(AppHostProject)))
            .ToList();

        foreach (var head in MauiHeads)
        {
            Assert.True(
                !referenced.Contains(head, StringComparer.OrdinalIgnoreCase),
                $"{AppHost}.csproj references {head}. The MAUI heads target frameworks the AppHost cannot "
                + "build, so a head is named by path and never by project reference.");
        }
    }

    /// <summary>
    /// Aspire 17 builds every <c>AddDotnetProject</c> resource in one traversal
    /// before any of them starts, explicit-start ones included. A MAUI head
    /// registered that way is built on every run, and on a machine without the
    /// MAUI workload that build fails and no resource starts. So the heads are
    /// processes that build when they are started.
    /// </summary>
    [Fact]
    public void No_maui_head_joins_the_coordinated_project_build()
    {
        var registrations = Regex.Matches(AppModelSource(), @"AddDotnetProject\([^)]*\)")
            .Select(match => match.Value)
            .ToList();

        Assert.NotEmpty(registrations);

        foreach (var head in MauiHeads)
        {
            Assert.DoesNotContain(registrations, registration =>
                registration.Contains(head + ".csproj", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Org ADR 0003: every frontend sends its browser logs to the dashboard,
    /// so a run's console errors are read beside the server's own and the E2E
    /// suite can fail on them.</summary>
    [Theory]
    [InlineData("AddDotnetProject(\"desktop-web-harness\"")]
    [InlineData("AddDotnetProject(\"mobile-web-harness\"")]
    [InlineData("AddDotnetProject(\"devpcs-web-harness\"")]
    [InlineData("AddDotnetProject(\"ui-storybook\"")]
    public void Every_frontend_sends_its_browser_logs_to_the_dashboard(string anchor)
    {
        Assert.Contains(".WithBrowserLogs()", Registration(anchor), StringComparison.Ordinal);
    }

    /// <summary>The local Cosmos emulator is served over HTTP: over HTTPS it can leave a write
    /// unanswered, and <c>sync</c> then answers 503. Goes with that workaround.</summary>
    [Fact]
    public void The_cosmos_emulator_is_served_over_http()
    {
        // Comments are dropped, so one that names the method does not count as calling it.
        var code = string.Join("\n", Registration("AddAzureCosmosDB(\"cosmos\")")
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        Assert.True(
            code.Contains(".WithoutHttpsCertificate()", StringComparison.Ordinal),
            "The cosmos emulator does not call .WithoutHttpsCertificate(). Its HTTPS listener never answers "
            + "some requests of about 4 KB, so a write hangs and sync answers 503.");
    }

    /// <summary>Forgetting the phone's pairing is the routine the E2E suite runs
    /// before a conference day; it is the AppHost's command, so the suite, the
    /// dashboard and an agent all run the same steps.</summary>
    [Fact]
    public void Forgetting_the_phone_pairing_is_a_command_of_the_mobile_harness()
    {
        var harness = Registration("AddDotnetProject(\"mobile-web-harness\"");

        Assert.Contains("\"forget-pairing\"", harness, StringComparison.Ordinal);
        Assert.Contains("PhonePairingReset.RunAsync(", harness, StringComparison.Ordinal);

        var suite = File.ReadAllText(RepositoryRoot.File("tests", "Backlog.EndToEndTests", "PhoneHarness.cs"));
        Assert.Contains("\"forget-pairing\"", suite, StringComparison.Ordinal);
    }

    /// <summary>
    /// An emulator reaches the host over its own loopback, not the developer's, so
    /// <c>sync</c> has to be published through a tunnel before the Android head can
    /// see it at all.
    ///
    /// <para>That takes both halves of the reference, which is why both are read
    /// here. The tunnel's own <c>WithReference(sync)</c> is what opens a port for
    /// <c>sync</c>'s endpoint; the head's <c>WithReference(sync, mobileTunnel)</c>
    /// is what makes the head resolve <c>sync</c> through that port. With only the
    /// second the tunnel forwards nothing, and the app model still builds, still
    /// starts, and still passes every other rule in this file — the head simply
    /// never reaches sync.</para>
    /// </summary>
    [Fact]
    public void The_maui_android_head_reaches_sync_through_an_anonymous_dev_tunnel()
    {
        var tunnel = Registration("AddDevTunnel(");

        Assert.Contains("WithReference(sync)", tunnel, StringComparison.Ordinal);
        Assert.Contains("WithAnonymousAccess()", tunnel, StringComparison.Ordinal);

        var registration = Registration("AddMauiProject(");

        Assert.Contains("AddAndroidEmulator()", registration, StringComparison.Ordinal);
        Assert.Contains("WithOtlpDevTunnel(", registration, StringComparison.Ordinal);
        Assert.Contains("WithReference(sync, mobileTunnel)", registration, StringComparison.Ordinal);
        Assert.Contains("WithExplicitStart()", registration, StringComparison.Ordinal);
    }

    /// <summary>The MSBuild <c>Run</c> target is still the only way to deploy the
    /// head to an already-attached device, which is what most local runs have. The
    /// MAUI resource is an addition beside it, not a replacement for it.</summary>
    [Fact]
    public void The_executable_android_launch_stays_registered()
    {
        var model = AppModelSource();

        Assert.Contains("AddExecutable(", model, StringComparison.Ordinal);
        Assert.Contains("\"mobile-android\"", model, StringComparison.Ordinal);
    }

    /// <summary>
    /// The head used to be pinned to its Android target framework in the argument list,
    /// so running it against anything else meant editing the app model. Aspire 13.5
    /// lets a resource command take arguments, which is where that choice belongs.
    /// </summary>
    [Fact]
    public void The_android_target_framework_is_chosen_through_a_command_argument()
    {
        var model = AppModelSource();

        Assert.Contains("new InteractionInput", model, StringComparison.Ordinal);
        Assert.Contains("context.Arguments.GetString(", model, StringComparison.Ordinal);

        var registration = Registration("\"mobile-android\"");

        Assert.Contains("WithCommand(", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("\"-f\", \"net11.0-android\"", registration, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every worktree of this repository shares one <c>Backlog.Debug</c> workspace,
    /// so a reset here is felt by every session running beside it. The rule is that
    /// it removes named files rather than a folder: a command that deletes a
    /// directory tree deletes whatever else happened to be in it.
    /// </summary>
    [Fact]
    public void Resetting_local_data_removes_named_files_rather_than_a_folder()
    {
        var reset = File.ReadAllText(RepositoryRoot.File(LocalDataResetSource));

        Assert.Contains("backlog.db", reset, StringComparison.Ordinal);
        Assert.Contains("-wal", reset, StringComparison.Ordinal);
        Assert.Contains("-shm", reset, StringComparison.Ordinal);
        Assert.Contains("settings.json", reset, StringComparison.Ordinal);

        Assert.DoesNotContain("Directory.Delete", reset, StringComparison.Ordinal);
    }

    /// <summary>
    /// The reset command copies the workspace folder name out of
    /// <c>WorkspaceSettingsStore</c> rather than referencing it, so that the AppHost,
    /// which adds every project by path and references none, builds no infrastructure. A
    /// copy silently drifts, and this one drifts destructively: if the AppHost
    /// resolves <c>Backlog.Debug</c> while the harness beside it reads
    /// <c>Backlog</c>, the reset reports success against a store nothing is using
    /// and leaves the live one untouched. Both halves of the <c>#if DEBUG</c> have
    /// to match, which is the part a single-configuration build never notices.
    /// </summary>
    [Fact]
    public void Resetting_local_data_resolves_the_same_workspace_folder_the_app_does()
    {
        var reset = File.ReadAllText(RepositoryRoot.File(LocalDataResetSource));

        var store = File.ReadAllText(RepositoryRoot.File(
            "src", "Infrastructure", "Backlog.Infrastructure.FileSystem", "Workspace",
            "WorkspaceSettingsStore.cs"));

        foreach (var folder in FolderNamesByConfiguration(store))
        {
            Assert.True(
                FolderNamesByConfiguration(reset).Contains(folder),
                $"WorkspaceSettingsStore resolves \"{folder}\" in one configuration and LocalDataReset does not. "
                + "The reset would delete from a folder the running harness is not reading.");
        }
    }

    /// <summary>
    /// The command promises first-run state, and what the shell is showing is part
    /// of that: <c>Home</c> reopens on the surface it last remembered, so a reset
    /// that leaves the remembered surface behind hands the next run a Dashboard
    /// takeover already on screen. That has already been mistaken once for the
    /// takeover opening and closing itself, because the first click on the toggle
    /// closes it rather than opening it.
    /// </summary>
    [Fact]
    public void Resetting_local_data_forgets_the_surface_the_shell_was_last_showing()
    {
        var reset = File.ReadAllText(RepositoryRoot.File(LocalDataResetSource));

        Assert.Contains(ShellNavigationFileName, reset, StringComparison.Ordinal);

        // The description is the promise someone reads before running it, so it has
        // to name what actually goes. It under-promised for as long as the reset
        // left the surface behind, and either half drifting back is the same bug.
        var description = Description(Registration("\"reset-local-data\""));

        Assert.Contains("surface", description, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The <c>Description</c> a command's <c>CommandOptions</c> declares,
    /// with its string concatenation folded away so a phrase split across lines
    /// still reads as one sentence.</summary>
    private static string Description(string registration)
    {
        var match = Regex.Match(
            registration,
            """Description\s*=\s*((?:"[^"]*"\s*\+?\s*)+)""");

        Assert.True(match.Success, "The reset-local-data command declares no Description.");

        return string.Concat(Regex.Matches(match.Groups[1].Value, "\"([^\"]*)\"").Select(part => part.Groups[1].Value));
    }

    /// <summary>
    /// The harness decides where it keeps the remembered surface, and the AppHost
    /// has to delete that same file. Neither can reference the other — the reason
    /// <see cref="LocalDataReset"/> copies its constants at all — so the file name
    /// and the environment variable that overrides it are asserted to match
    /// instead. A copy that drifts here deletes nothing and reports success.
    /// </summary>
    [Fact]
    public void Resetting_local_data_names_the_same_shell_navigation_file_the_harness_reads()
    {
        var reset = File.ReadAllText(RepositoryRoot.File(LocalDataResetSource));

        var harness = File.ReadAllText(RepositoryRoot.File(
            "src", "Harness", "Backlog.Desktop.WebHarness", "Program.cs"));

        Assert.Contains(ShellNavigationFileName, harness, StringComparison.Ordinal);
        Assert.Contains(ShellNavigationPathVariable, harness, StringComparison.Ordinal);

        Assert.True(
            reset.Contains(ShellNavigationPathVariable, StringComparison.Ordinal),
            $"The harness lets {ShellNavigationPathVariable} move the remembered surface, but the reset does not "
            + "read it — so a harness pointed elsewhere keeps its surface through a reset.");
    }

    /// <summary>The file the desktop harness keeps its remembered surface in, and
    /// the variable that moves it. Named here rather than inline so both tests
    /// above fail together when either side is renamed.</summary>
    private const string ShellNavigationFileName = "shell-navigation.settings.json";

    private const string ShellNavigationPathVariable = "BACKLOG_SHELL_NAVIGATION_SETTINGS_PATH";

    /// <summary>The workspace folder names a file declares, in both halves of its
    /// <c>#if DEBUG</c>. Matched on the const declaration rather than the whole file
    /// so a folder name that only appears in prose does not count as agreement.</summary>
    private static HashSet<string> FolderNamesByConfiguration(string source) =>
        [.. Regex
            .Matches(source, """(?:AppDataFolderName|WorkspaceFolderName)\s*=\s*"([^"]+)";""")
            .Select(match => match.Groups[1].Value)];

    /// <summary>A reset is destructive and it is shared, so it is reachable only by
    /// someone choosing it in the dashboard — never from a startup path, a
    /// <c>WaitFor</c>, or a lifecycle hook.</summary>
    [Fact]
    public void Resetting_local_data_is_only_ever_a_command()
    {
        var model = AppModelSource();

        // The destructive entry point specifically. ResolveRoot is also called from
        // the app model, from just outside the registration, so the confirmation can
        // name the folder it would delete from — reading that path is not what this
        // test exists to keep off a startup path.
        var reached = Occurrences(model, "LocalDataReset.Run(");

        Assert.True(reached.Count > 0, "The app model never reaches LocalDataReset, so the command does nothing.");

        foreach (var index in reached)
        {
            var registration = RegistrationAround(model, index);

            Assert.True(
                registration.Contains("WithCommand(", StringComparison.Ordinal)
                    && registration.Contains("reset-local-data", StringComparison.Ordinal),
                "LocalDataReset is reached from something other than the reset-local-data command. Wiping "
                + "the workspace every other worktree shares has to stay something a person chooses, not "
                + "something a run does on the way past.");
        }
    }

    /// <summary>The run and diagnose procedures are the brief every flow run reads
    /// before it starts the app. A runtime fact missing from them is one a run
    /// discovers the hard way.</summary>
    [Theory]
    [InlineData("telemetry filtering")]
    [InlineData("remembered surface")]
    public void The_runtime_procedures_carry_the_runtime_facts(string fact)
    {
        var text = string.Concat(RuntimeProcedures.Select(path => File.ReadAllText(RepositoryRoot.File(path))));

        Assert.True(
            text.Contains(fact, StringComparison.OrdinalIgnoreCase),
            $"Neither the run nor the diagnose procedure mentions '{fact}'. Every flow run reads them before "
            + "starting the app, so a fact missing from them leaves the run working from a stale brief.");
    }

    /// <summary>The README resource table is the first thing anyone reads before
    /// starting the app, so a resource missing from it is a resource nobody knows
    /// to start.</summary>
    [Theory]
    [InlineData("mobile-maui")]
    [InlineData("mobile-tunnel")]
    public void The_readme_resource_table_names_every_registered_resource(string resource)
    {
        Assert.Contains(resource, Readme(), StringComparison.Ordinal);
    }

    /// <summary>Local ADR 0095 §1: Backlog calls no hosted model, so a run starts none — no
    /// Foundry Local, no model stand-in — and the AppHost takes no hosting package for one.</summary>
    [Fact]
    public void The_app_model_starts_no_model()
    {
        var model = AppModelSource();

        Assert.DoesNotContain("AddFoundry(", model, StringComparison.Ordinal);
        Assert.DoesNotContain("azure-foundry-test", model, StringComparison.Ordinal);
        Assert.DoesNotContain(
            Csproj().Descendants("PackageReference"),
            reference => (string?)reference.Attribute("Include") == "Aspire.Hosting.Foundry");
    }

    private static string Readme() => File.ReadAllText(RepositoryRoot.File("README.md"));

    /// <summary>The declared package versions, by package name.</summary>
    private static Dictionary<string, string> PackageVersions() =>
        XDocument.Load(RepositoryRoot.File("Directory.Packages.props"))
            .Descendants("PackageVersion")
            .ToDictionary(
                element => (string?)element.Attribute("Include") ?? "",
                element => (string?)element.Attribute("Version") ?? "",
                StringComparer.OrdinalIgnoreCase);

    /// <summary>The release a package version belongs to, with any preview suffix
    /// dropped: <c>13.5.3-preview.1.26425.3</c> and <c>13.5.3</c> are the same
    /// release.</summary>
    private static string Release(string version) => version.Split("-")[0];

    private static XDocument Csproj() => XDocument.Load(RepositoryRoot.File(AppHostProject));

    private static string AppModelSource() =>
        File.ReadAllText(RepositoryRoot.File(AppModel)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static List<int> Occurrences(string source, string value)
    {
        var found = new List<int>();

        for (var index = source.IndexOf(value, StringComparison.Ordinal);
             index >= 0;
             index = source.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            found.Add(index);
        }

        return found;
    }

    /// <summary>
    /// One resource registration, read from <paramref name="anchor"/> up to the
    /// next one.
    ///
    /// <para>The registration rather than the statement is the unit a rule is
    /// about, because asking whether the file contains <c>WithExplicitStart()</c>
    /// somewhere would pass on any other resource's opt-out. It cannot be the
    /// statement: a chain that configures arguments or runs a command carries
    /// semicolons of its own inside a lambda, and reading to the first one stops
    /// halfway through the resource.</para>
    /// </summary>
    private static string Registration(string anchor)
    {
        var model = AppModelSource();
        var start = model.IndexOf(anchor, StringComparison.Ordinal);

        Assert.True(start >= 0, $"The app model has no registration containing '{anchor}'.");

        return model[start..NextRegistration(model, start)];
    }

    /// <summary>The registration <paramref name="index"/> falls inside.</summary>
    private static string RegistrationAround(string model, int index)
    {
        var start = model.LastIndexOf(Registers, index, StringComparison.Ordinal);

        return model[Math.Max(start, 0)..NextRegistration(model, index)];
    }

    /// <summary>Where the registration after <paramref name="index"/> begins, or
    /// the end of the app model when it is the last one.</summary>
    private static int NextRegistration(string model, int index)
    {
        var next = model.IndexOf(Registers, index + Registers.Length, StringComparison.Ordinal);

        return next < 0 ? model.Length : next;
    }

    /// <summary>What every registration in the app model starts with.</summary>
    private const string Registers = "builder.Add";
}
