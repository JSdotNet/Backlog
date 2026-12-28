using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// A module's shell surface is reached only through its registration (local ADR 0098
/// §1). Each module's <c>.UI</c> project registers a <c>ShellSurface</c> whose
/// component is <c>typeof(...)</c> of one of its own components, and the shell renders
/// it through <c>DynamicComponent</c> from the catalog. If
/// <c>Backlog.Desktop.UI</c> named that component — rendered it as a tag, or as a
/// type — the module's screen would be a shell edit again, and a window or a page
/// that renders from the catalog would no longer see what the main window shows.
///
/// <para>
/// A text scan over the source, like the other composition rules here: it finds every
/// <c>new ShellSurface(...)</c> under <c>src/Modules</c>, takes the component its
/// <c>typeof</c> names, and asks that no <c>.razor</c> or <c>.cs</c> file of
/// <c>src/App/Backlog.Desktop.UI</c> mention that name as a word. Comments count —
/// a component the shell only talks about can be named in prose with a
/// <c>&lt;c&gt;</c> it does not mind losing.
/// </para>
/// </summary>
public partial class ShellSurfaceRegistrationTests
{
    [Fact]
    public void A_module_surface_component_is_not_named_by_the_desktop_shell()
    {
        var components = RegisteredSurfaceComponents().ToList();

        // The five views and the takeovers a module draws register one each; an empty
        // list would pass for the wrong reason.
        foreach (var expected in new[]
        {
            "DevbookSurface", "TasksSurface", "BoardSurface", "CalendarSurface", "RoadmapSurface", "GoalsSurface",
            "InboxSurface", "WeeklyReviewSurface", "EventsSurface", "SessionsSurface", "PullRequestsSurface", "InsightsSurface", "NotificationsSurface", "ToolsSurface", "AtlasSurface",
            "DevbookDemoSurface", "DevbookAtlasSurface",
        })
        {
            Assert.Contains(components, component => component.Name == expected);
        }

        var shell = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop.UI"));
        var shellFiles = Repository.SourceFilesUnder(shell, ".razor", ".cs")
            .Select(file => (Path: Repository.RelativePath(file), Text: File.ReadAllText(file.FullName)))
            .ToList();
        Assert.NotEmpty(shellFiles);

        var offenders = (
            from component in components
            from file in shellFiles
            where Regex.IsMatch(file.Text, $@"\b{Regex.Escape(component.Name)}\b")
            select $"{file.Path} names {component.Name}, registered by {component.RegisteredIn}").ToList();

        Assert.True(
            offenders.Count == 0,
            "The desktop shell names a module's surface component. Reach it through the module's ShellSurface "
            + "registration and the surface catalog instead:\n" + string.Join('\n', offenders));
    }

    [Theory]
    [InlineData("AddDevbookSurface(")]
    [InlineData("AddDevbookDemoSurface(")]
    [InlineData("AddTasksSurfaces(")]
    [InlineData("AddCalendarSurface(")]
    [InlineData("AddRoadmapSurface(")]
    [InlineData("AddGoalsSurface(")]
    [InlineData("AddInboxSurface(")]
    [InlineData("AddWeeklyReviewSurface(")]
    [InlineData("AddFactoryTab(")]
    [InlineData("AddEventsSurface(")]
    [InlineData("AddSessionsSurface(")]
    [InlineData("AddPullRequestsSurface(")]
    [InlineData("AddInsightsSurface(")]
    [InlineData("AddNotificationsSurface(")]
    [InlineData("AddToolsSurface(")]
    [InlineData("AddAtlasSurface(")]
    public void The_desktop_composition_registers_each_module_surface(string registration) =>
        Assert.Contains(registration, Repository.DesktopCompositionSource(), StringComparison.Ordinal);

    /// <summary>
    /// The Factory's page is a tab it supplies to the Devbook (local ADR 0094 §23): the shell
    /// and the Devbook draw it from the registration, so neither names its component, its
    /// registration or its id.
    /// </summary>
    [Fact]
    public void No_shell_or_devbook_source_names_the_factory_page()
    {
        var files = new[] { Path.Combine("src", "App", "Backlog.Desktop.UI"), Path.Combine("src", "Modules", "Devbook") }
            .SelectMany(folder => Repository.SourceFilesUnder(new DirectoryInfo(Path.Combine(Repository.Root.FullName, folder)), ".razor", ".cs"))
            .ToList();
        Assert.NotEmpty(files);
        Assert.Contains("AddFactoryTab(", Repository.DesktopCompositionSource(), StringComparison.Ordinal);

        var offenders = files
            .Where(file => FactoryPage().IsMatch(File.ReadAllText(file.FullName)))
            .Select(Repository.RelativePath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These files name the Factory's page. Reach it through DevbookScope.SuppliedTabs instead: " + string.Join(", ", offenders));
    }

    [GeneratedRegex(@"\bFactorySurface\b|\bFactoryTabRegistration\b|\bAddFactoryTab\b|""factory""")]
    private static partial Regex FactoryPage();

    /// <summary>The component of every <c>ShellSurface</c> a module constructs.</summary>
    private static IEnumerable<(string Name, string RegisteredIn)> RegisteredSurfaceComponents()
    {
        var modules = new DirectoryInfo(Path.Combine(Repository.Root.FullName, "src", "Modules"));

        foreach (var file in Repository.SourceFilesUnder(modules, ".cs"))
        {
            var text = File.ReadAllText(file.FullName);
            foreach (Match registration in SurfaceRegistration().Matches(text))
            {
                yield return (registration.Groups["component"].Value, Repository.RelativePath(file));
            }
        }
    }

    /// <summary><c>new ShellSurface(</c>, then the first <c>typeof(X)</c> before the
    /// call closes — the component argument.</summary>
    [GeneratedRegex(@"new\s+ShellSurface\s*\((?:[^;]*?)typeof\(\s*(?:[\w.]+\.)?(?<component>\w+)\s*\)", RegexOptions.Singleline)]
    private static partial Regex SurfaceRegistration();
}
