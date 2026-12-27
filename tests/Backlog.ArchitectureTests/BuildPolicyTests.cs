using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The build policy lives in a handful of root files — <c>.editorconfig</c>,
/// <c>Directory.Build.props</c>, <c>global.json</c> — and in the flags the pull
/// request workflow passes. None of them fails anything when a line goes
/// missing: a dropped analyzer setting or a floating SDK just lets the warning
/// count drift back up, which is how the solution reached 75 warnings with
/// nobody deciding it should. These tests are what notices the line going.
/// </summary>
public partial class BuildPolicyTests
{
    private static XDocument RootProps() => XDocument.Load(RepositoryRoot.File("Directory.Build.props"));

    private static string EditorConfig() => File.ReadAllText(RepositoryRoot.File(".editorconfig"));

    private static IEnumerable<string> Workflows() =>
        Directory.EnumerateFiles(RepositoryRoot.Directory(".github", "workflows"), "*.yml");

    /// <summary>The value of the first element named <paramref name="property"/>
    /// in the root props, whatever group holds it.</summary>
    private static XElement? RootProperty(string property) =>
        RootProps().Descendants(property).FirstOrDefault();

    [Fact]
    public void The_root_editorconfig_describes_the_csharp_style()
    {
        var config = EditorConfig();

        Assert.Matches(@"(?m)^root\s*=\s*true\s*$", config);
        Assert.Contains("csharp_style_namespace_declarations", config, StringComparison.Ordinal);
        Assert.Contains("csharp_style_var_", config, StringComparison.Ordinal);
        Assert.Contains("csharp_style_expression_bodied_", config, StringComparison.Ordinal);
        Assert.Contains("dotnet_naming_rule.", config, StringComparison.Ordinal);
        Assert.Contains("dotnet_analyzer_diagnostic.", config, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AnalysisLevel", "latest")]
    [InlineData("EnforceCodeStyleInBuild", "true")]
    [InlineData("Deterministic", "true")]
    public void The_root_props_sets_the_analysis_defaults(string property, string expected)
    {
        var element = RootProperty(property);

        Assert.NotNull(element);
        Assert.Equal(expected, element.Value.Trim(), ignoreCase: true);
    }

    /// <summary>A continuous-integration build rewrites source paths in the
    /// PDBs, which is right on a runner and wrong on a developer's machine —
    /// a debugger there could no longer find the files.</summary>
    [Fact]
    public void Continuous_integration_build_is_set_only_on_a_ci_runner()
    {
        var element = RootProperty("ContinuousIntegrationBuild");

        Assert.NotNull(element);
        Assert.Equal("true", element.Value.Trim(), ignoreCase: true);

        var condition = element.Attribute("Condition")?.Value
            ?? element.Parent?.Attribute("Condition")?.Value;

        Assert.NotNull(condition);
        Assert.Contains("GITHUB_ACTIONS", condition, StringComparison.Ordinal);
    }

    /// <summary>
    /// The exhaustive-switch pair (CS8509 an error, CS8524 off) is one policy
    /// set once, not a thing each project that switches over an enum has to
    /// remember. A project that restates it is a project that can restate it
    /// differently.
    /// </summary>
    [Fact]
    public void The_exhaustive_switch_pair_is_set_once_at_the_root()
    {
        Assert.Contains("CS8509", RootProperty("WarningsAsErrors")?.Value ?? "", StringComparison.Ordinal);
        Assert.Contains("CS8524", RootProperty("NoWarn")?.Value ?? "", StringComparison.Ordinal);

        var restated = Repository.ProjectsUnder("src")
            .Concat(Repository.ProjectsUnder("tests"))
            .Where(project =>
            {
                var text = File.ReadAllText(project.FullName);
                return text.Contains("CS8509", StringComparison.Ordinal)
                    || text.Contains("CS8524", StringComparison.Ordinal);
            })
            .Select(project => project.Name)
            .ToList();

        Assert.True(
            restated.Count == 0,
            "The CS8509/CS8524 pair lives in the root Directory.Build.props; remove it from: " + string.Join(", ", restated));
    }

    /// <summary>
    /// Every await in the infrastructure adapters gives up the captured context,
    /// because they are called from UI threads they know nothing about. The
    /// analyzer that says so is scoped to that folder: the UI projects want the
    /// context back.
    /// </summary>
    [Fact]
    public void ConfigureAwait_is_a_rule_for_the_infrastructure_projects_only()
    {
        var sections = EditorConfigSections(EditorConfig());

        var scoped = sections
            .Where(section => section.Body.Any(line => Regex.IsMatch(line, @"^dotnet_diagnostic\.CA2007\.severity\s*=\s*(warning|error)\s*$")))
            .Select(section => section.Glob)
            .ToList();

        Assert.Equal(["src/Infrastructure/**.cs"], scoped);
    }

    /// <summary>
    /// Org ADR 0001: <c>global.json</c> pins the SDK and rolls forward to the
    /// latest feature band, so a machine with a newer band of the same major still
    /// builds while an older major never does.
    /// </summary>
    [Fact]
    public void Global_json_pins_the_sdk_and_rolls_forward_to_the_latest_feature_band()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(RepositoryRoot.File("global.json")));
        var root = json.RootElement;

        Assert.True(root.TryGetProperty("sdk", out var sdk), "global.json must pin the SDK.");
        Assert.Matches(@"^\d+\.\d+\.\d{3}$", sdk.GetProperty("version").GetString());
        Assert.Equal("latestFeature", sdk.GetProperty("rollForward").GetString());

        // The test runner opt-in `dotnet test` depends on stays beside the pin.
        Assert.Equal("Microsoft.Testing.Platform", root.GetProperty("test").GetProperty("runner").GetString());
    }

    /// <summary>A workflow that names its own SDK version is one that builds with
    /// something other than what global.json says developers build with.</summary>
    [Fact]
    public void Every_workflow_installs_the_sdk_global_json_names()
    {
        var offenders = Workflows()
            .SelectMany(file => SetupDotnetSteps(File.ReadAllLines(file))
                .Where(step => !step.Any(line => Regex.IsMatch(line, @"^\s*global-json-file:\s*global\.json\s*$"))
                            || step.Any(line => line.TrimStart().StartsWith("dotnet-version:", StringComparison.Ordinal)))
                .Select(_ => Path.GetFileName(file)))
            .ToList();

        Assert.NotEmpty(Workflows().SelectMany(file => SetupDotnetSteps(File.ReadAllLines(file))));
        Assert.True(
            offenders.Count == 0,
            "setup-dotnet must read global-json-file: global.json, not a dotnet-version, in: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// Org ADR 0001: warnings are errors in every build, on a developer's machine
    /// as much as in the pull request, so a new warning stops where it is written
    /// rather than after the work is pushed. Set once at the root, with no
    /// condition, and turned off by no project.
    /// </summary>
    [Fact]
    public void Every_build_treats_warnings_as_errors()
    {
        var element = RootProperty("TreatWarningsAsErrors");

        Assert.NotNull(element);
        Assert.Equal("true", element.Value.Trim(), ignoreCase: true);
        Assert.Null(element.Attribute("Condition"));
        Assert.Null(element.Parent?.Attribute("Condition"));

        var optedOut = Repository.ProjectsUnder("src")
            .Concat(Repository.ProjectsUnder("tests"))
            .Where(project => File.ReadAllText(project.FullName).Contains("TreatWarningsAsErrors", StringComparison.Ordinal))
            .Select(project => project.Name)
            .ToList();

        Assert.True(
            optedOut.Count == 0,
            "TreatWarningsAsErrors is set once in the root Directory.Build.props; remove it from: " + string.Join(", ", optedOut));
    }

    /// <summary>The C# version is the SDK's default (org ADR 0001): a
    /// <c>LangVersion</c> anywhere in the shared props or a project file would
    /// pin it past or behind what <c>global.json</c>'s SDK ships.</summary>
    [Fact]
    public void No_project_sets_its_own_language_version()
    {
        var root = Repository.Root.FullName;
        var setting = Directory.EnumerateFiles(root, "*.props")
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.*", SearchOption.AllDirectories))
            .Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path).Contains("<LangVersion>", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(Repository.Root.FullName, path));

        Assert.Empty(setting);
    }

    /// <summary>A package declared centrally resolves at that version wherever
    /// it appears, transitively too (org ADR 0002).</summary>
    [Fact]
    public void Central_package_management_pins_transitive_versions()
    {
        var pinning = XDocument.Load(RepositoryRoot.File("Directory.Packages.props"))
            .Descendants("CentralPackageTransitivePinningEnabled")
            .Single();

        Assert.Equal("true", pinning.Value.Trim());
        Assert.Null(pinning.Attribute("Condition"));
    }

    /// <summary>nuget.org is the one package source, and it carries the 72-hour
    /// minimum publish age org ADR 0002 sets. A source added without the
    /// attribute would drop the age back to zero for whatever it serves. The owner's
    /// own packages are the only exception.</summary>
    [Fact]
    public void The_one_package_source_carries_the_minimum_publish_age()
    {
        var configuration = XDocument.Load(RepositoryRoot.File("nuget.config")).Root!;
        var sources = configuration.Element("packageSources")!;

        Assert.NotNull(sources.Element("clear"));
        var source = Assert.Single(sources.Elements("add"));
        Assert.Equal("https://api.nuget.org/v3/index.json", (string?)source.Attribute("value"));
        Assert.Equal("72", (string?)source.Attribute("minPublishAgeHours"));

        var exception = Assert.Single(configuration.Elements("minPublishAgeExceptions").Elements());
        Assert.Equal("package", exception.Name.LocalName);
        Assert.Equal("JSdotNet.*", (string?)exception.Attribute("pattern"));
    }

    /// <summary>The solution is the XML <c>Backlog.slnx</c> (org ADR 0004), and
    /// the filter the pull request restores and builds names it.</summary>
    [Fact]
    public void The_solution_is_an_slnx_the_filter_names()
    {
        Assert.Empty(Directory.EnumerateFiles(Repository.Root.FullName, "*.sln"));

        using var filter = JsonDocument.Parse(File.ReadAllText(RepositoryRoot.File("Backlog.WithoutAppHeads.slnf")));
        Assert.Equal("Backlog.slnx", filter.RootElement.GetProperty("solution").GetProperty("path").GetString());
    }

    /// <summary>
    /// No project references YamlDotNet since the markdown task store retired (local ADR 0086), so
    /// Central Package Management declares it only to lift the copy Aspire brings in past a security
    /// advisory: the comment right above the entry names that advisory, and a committed lock file
    /// resolves the package at exactly the declared version.
    /// </summary>
    /// <remarks>Rule: .devbook/architecture/adr/guidelines/0002-package-management.md</remarks>
    [Fact]
    public void Central_package_management_declares_yaml_only_to_lift_it_past_an_advisory()
    {
        var pins = XDocument.Load(RepositoryRoot.File("Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Where(p => string.Equals((string?)p.Attribute("Include"), "YamlDotNet", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var resolved = SolutionProjects()
            .Select(LockFileBeside)
            .Where(File.Exists)
            .SelectMany(lockFile => ResolvedVersions(lockFile, "YamlDotNet"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var pin in pins)
        {
            var version = (string?)pin.Attribute("Version");

            Assert.True(
                pin.PreviousNode is XComment comment && AdvisoryId().IsMatch(comment.Value),
                $"YamlDotNet {version} needs a comment right above it naming the GHSA advisory it pins past.");
            Assert.True(
                version is not null && resolved.Contains(version),
                $"No committed packages.lock.json resolves YamlDotNet {version}; drop the pin or restore and commit the lock files.");
        }
    }

    /// <summary>The versions <paramref name="lockFile"/> resolves <paramref name="package"/>
    /// at, one per target framework that has it; empty when none does.</summary>
    private static List<string> ResolvedVersions(string lockFile, string package)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(lockFile));

        return document.RootElement.GetProperty("dependencies").EnumerateObject()
            .Select(framework => framework.Value.TryGetProperty(package, out var entry)
                && entry.TryGetProperty("resolved", out var version)
                    ? version.GetString()
                    : null)
            .OfType<string>()
            .ToList();
    }

    /// <summary>The MAUI heads, the only solution projects without a lock
    /// file: their restore graph changes with the runtime identifier each
    /// workflow passes, so one committed file could not match them all.</summary>
    private static readonly string[] AppHeads =
    [
        "src/App/Backlog.Desktop/Backlog.Desktop.csproj",
        "src/App/Backlog.DevPcs/Backlog.DevPcs.csproj",
        "src/App/Backlog.Mobile/Backlog.Mobile.csproj",
    ];

    /// <summary>Every project <c>Backlog.slnx</c> lists, as a forward-slash path
    /// relative to the root.</summary>
    private static List<string> SolutionProjects() =>
        SolutionProject().Matches(Repository.SolutionProjects())
            .Select(match => match.Groups[1].Value.Replace('\\', '/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

    private static string LockFileBeside(string project) =>
        Path.Combine(Path.GetDirectoryName(Path.Combine(Repository.Root.FullName, project))!, "packages.lock.json");

    /// <summary>
    /// Lock files are on for the whole solution from one line, so a new project
    /// gets one without anyone remembering to ask. Unconditioned: a lock file
    /// written only on some machines is one the pull request's locked restore
    /// cannot rely on (issue #748).
    /// </summary>
    [Fact]
    public void The_root_props_turns_lock_files_on_for_every_project()
    {
        var element = RootProperty("RestorePackagesWithLockFile");

        Assert.NotNull(element);
        Assert.Equal("true", element.Value.Trim(), ignoreCase: true);
        Assert.Null(element.Attribute("Condition"));
        Assert.Null(element.Parent?.Attribute("Condition"));
    }

    /// <summary>The pull request restores in locked mode, which fails on a
    /// project whose lock file was never committed — but only on GitHub. This
    /// says which project, before the push.</summary>
    [Fact]
    public void Every_solution_project_but_the_app_heads_commits_its_lock_file()
    {
        var projects = SolutionProjects();
        Assert.NotEmpty(projects);

        var missing = projects
            .Where(project => !AppHeads.Contains(project, StringComparer.OrdinalIgnoreCase))
            .Where(project => !File.Exists(LockFileBeside(project)))
            .ToList();

        Assert.True(
            missing.Count == 0,
            "Run `dotnet restore Backlog.WithoutAppHeads.slnf` and commit the packages.lock.json it writes beside: "
            + string.Join(", ", missing));
    }

    /// <summary>The heads opt out in their own project file, where the next
    /// reader of it sees why, rather than by a condition at the root.</summary>
    [Theory]
    [InlineData("src/App/Backlog.Desktop/Backlog.Desktop.csproj")]
    [InlineData("src/App/Backlog.DevPcs/Backlog.DevPcs.csproj")]
    [InlineData("src/App/Backlog.Mobile/Backlog.Mobile.csproj")]
    public void Each_app_head_opts_out_of_lock_files(string head)
    {
        Assert.Contains(head, AppHeads);
        Assert.Contains(head, SolutionProjects(), StringComparer.OrdinalIgnoreCase);

        var optOut = XDocument.Load(Path.Combine(Repository.Root.FullName, head))
            .Descendants("RestorePackagesWithLockFile")
            .SingleOrDefault();

        Assert.NotNull(optOut);
        Assert.Equal("false", optOut.Value.Trim(), ignoreCase: true);
        Assert.False(File.Exists(LockFileBeside(head)), $"{head} opts out, so no packages.lock.json belongs beside it.");
    }

    private sealed record Section(string Glob, IReadOnlyList<string> Body);

    private static List<Section> EditorConfigSections(string config)
    {
        var sections = new List<Section>();
        string? glob = null;
        var body = new List<string>();

        foreach (var raw in config.Split('\n'))
        {
            var line = raw.Trim();
            var header = SectionHeader().Match(line);
            if (header.Success)
            {
                if (glob is not null) sections.Add(new Section(glob, body));
                glob = header.Groups[1].Value;
                body = [];
            }
            else if (glob is not null && line.Length > 0 && !line.StartsWith('#'))
            {
                body.Add(line);
            }
        }

        if (glob is not null) sections.Add(new Section(glob, body));
        return sections;
    }

    /// <summary>Each <c>uses: actions/setup-dotnet</c> step with the lines
    /// indented under it.</summary>
    private static IEnumerable<List<string>> SetupDotnetSteps(string[] lines) =>
        Steps(lines).Where(step => step.Any(line => line.Contains("actions/setup-dotnet", StringComparison.Ordinal)));

    /// <summary>A step starts at a <c>- name:</c> or <c>- uses:</c> item and runs
    /// to the next item at the same indentation or less.</summary>
    private static IEnumerable<List<string>> Steps(string[] lines)
    {
        List<string>? step = null;
        var indent = -1;

        foreach (var line in lines)
        {
            var item = StepItem().Match(line);
            var lineIndent = line.Length - line.TrimStart().Length;

            if (item.Success)
            {
                if (step is not null) yield return step;
                step = [line];
                indent = item.Groups[1].Length;
            }
            else if (step is not null && line.Trim().Length > 0 && lineIndent <= indent)
            {
                yield return step;
                step = null;
            }
            else
            {
                step?.Add(line);
            }
        }

        if (step is not null) yield return step;
    }

    [GeneratedRegex(@"^\[(.+)\]$")]
    private static partial Regex SectionHeader();

    [GeneratedRegex(@"^(\s*)- (name|uses):")]
    private static partial Regex StepItem();

    [GeneratedRegex(@"\bGHSA(-[0-9a-z]{4}){3}\b")]
    private static partial Regex AdvisoryId();

    [GeneratedRegex(@"""([^""]+\.csproj)""")]
    private static partial Regex SolutionProject();
}
